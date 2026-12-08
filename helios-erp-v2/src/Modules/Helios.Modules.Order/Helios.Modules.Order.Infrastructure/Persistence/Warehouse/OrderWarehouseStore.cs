using Helios.Modules.Order.Application.Integration.Warehouse;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Domain.Warehouse;
using Helios.Shared.Application.Models;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Order.Infrastructure.Persistence.Warehouse;

/// <summary>
/// Datenzugriff der Angebote an das Lager (<see cref="IOrderWarehouseStore"/>). Ohne ausdrückliche
/// Angabe gelten die Filter des Modells (Mandant, nicht gelöscht); wer gelöschte Zeilen liest, umgeht sie
/// und schränkt den Mandanten selbst ein.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Liste R-L27: über den Teilindex <c>ix_order_positions_ready_for_warehouse</c>
/// (<c>tenant_id, task_id</c>, Status 20, nicht gelöscht), dann Etappe und Auftrag über den Primärschlüssel.</item>
/// <item>Positionen einer Etappe bzw. eines Auftrags: Index auf <c>task_id</c> bzw. <c>order_id</c>.</item>
/// <item>Etappe zur Nummer: Auftrag über (<c>tenant_id, number</c>) unter nicht gelöschten Aufträgen, Etappe über
/// (<c>order_id, number</c>); nur wenn kein solcher Auftrag besteht, unter gelöschten (siehe
/// <see cref="DeletedOrderTaskQuery"/>).</item>
/// <item>Ids: höchstens 200, über den Primärschlüssel bzw. (<c>tenant_id, movement_id</c>).</item>
/// <item>Bedarf: Etappen über (<c>tenant_id, date_from</c>) im Zeitraum (höchstens 366 Tage), Positionen über
/// <c>task_id</c>, höchstens die verlangte Zahl Zeilen.</item>
/// </list>
/// </remarks>
internal sealed class OrderWarehouseStore(OrderDbContext context) : IOrderWarehouseStore, IDeletedWarehouseOrderReader
{
    public async Task<WarehouseOrderDto?> FindDeletedOrderAsync(int orderNumber, CancellationToken cancellationToken = default)
    {
        var row = await DeletedOrderQuery(orderNumber).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return row is null ? null : new WarehouseOrderDto(row.Id.Value, row.Number, true);
    }

    public async Task<PagedResult<WarehouseIssueTaskDto>> ListIssueTasksAsync(
        WarehouseIssueTaskFilter filter,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = IssueTasksQuery(filter);
        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        if (total == 0)
        {
            return PagedResult<WarehouseIssueTaskDto>.Empty(page, pageSize);
        }

        var rows = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<WarehouseIssueTaskDto> items = rows
            .Select(row => new WarehouseIssueTaskDto(
                row.TaskId.Value,
                row.OrderId.Value,
                row.OrderNumber,
                row.TaskNumber,
                row.DateFrom,
                row.DossierId,
                row.CustomerId,
                row.OpenPositionCount))
            .ToList();
        return PagedResult<WarehouseIssueTaskDto>.Create(items, page, pageSize, total);
    }

    public async Task<IReadOnlyList<WarehousePositionDto>> ListIssuePositionsAsync(Guid taskId, CancellationToken cancellationToken = default) =>
        ToDtos(await IssuePositionsQuery(taskId).ToListAsync(cancellationToken).ConfigureAwait(false));

    public async Task<WarehouseTaskDto?> FindTaskAsync(int orderNumber, int taskNumber, CancellationToken cancellationToken = default)
    {
        var row = await ActiveOrderTaskQuery(orderNumber, taskNumber).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            var orderExists = await context.Set<OrderEntry>()
                .AsNoTracking()
                .AnyAsync(order => order.Number == orderNumber, cancellationToken)
                .ConfigureAwait(false);
            if (!orderExists)
            {
                row = await DeletedOrderTaskQuery(orderNumber, taskNumber).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        return row is null ? null : ToDto(row);
    }

    public async Task<WarehouseTaskDto?> GetTaskAsync(Guid taskId, CancellationToken cancellationToken = default)
    {
        var row = await TaskByIdQuery(taskId).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return row is null ? null : ToDto(row);
    }

    public async Task<IReadOnlyList<WarehousePositionDto>> ListReturnPositionsAsync(Guid orderId, Guid? taskId, CancellationToken cancellationToken = default) =>
        ToDtos(await ReturnPositionsQuery(orderId, taskId).ToListAsync(cancellationToken).ConfigureAwait(false));

    public async Task<IReadOnlyList<WarehousePositionDto>> GetPositionsAsync(IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(positionIds);
        if (positionIds.Count == 0)
        {
            return [];
        }

        return ToDtos(await PositionsByIdQuery(positionIds).ToListAsync(cancellationToken).ConfigureAwait(false));
    }

    public async Task<IReadOnlyDictionary<Guid, Guid>> ListRecordedDeliveriesAsync(IReadOnlyCollection<Guid> movementIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(movementIds);
        if (movementIds.Count == 0)
        {
            return new Dictionary<Guid, Guid>();
        }

        var rows = await RecordedDeliveriesQuery(movementIds).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.ToDictionary(row => row.MovementId, row => row.PositionId.Value);
    }

    public async Task AddDeliveryAsync(OrderWarehouseDelivery delivery, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(delivery);
        await context.Set<OrderWarehouseDelivery>().AddAsync(delivery, cancellationToken).ConfigureAwait(false);
    }

    public int DiscardUnsavedChanges()
    {
        var discarded = 0;
        foreach (var entry in context.ChangeTracker.Entries().ToList())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.State = EntityState.Detached;
                    discarded++;
                    break;
                case EntityState.Modified:
                    entry.CurrentValues.SetValues(entry.OriginalValues);
                    entry.State = EntityState.Unchanged;
                    discarded++;
                    break;
                case EntityState.Deleted:
                    // Vor dem Löschen geänderte Werte zurücksetzen, sonst schriebe die nächste Speicherung sie.
                    entry.CurrentValues.SetValues(entry.OriginalValues);
                    entry.State = EntityState.Unchanged;
                    discarded++;
                    break;
            }
        }

        return discarded;
    }

    public async Task<IReadOnlyList<WarehouseDemandRowDto>> ListDemandAsync(WarehouseDemandFilter filter, int limit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var rows = await DemandQuery(filter).Take(Math.Max(1, limit)).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows
            .Select(row => new WarehouseDemandRowDto(
                row.OrderId.Value,
                row.OrderNumber,
                row.TaskId.Value,
                row.TaskNumber,
                row.DateFrom,
                row.CustomerId,
                row.ItemId,
                row.Quantity))
            .ToList();
    }

    // ---- Abfragen (auch für die Prüfung der erzeugten Anweisung) ---------------------------------

    /// <summary>R-L27: Etappen mit Anzahl auszulagernder Positionen, nach Auftrags- und Etappennummer.</summary>
    internal IQueryable<IssueTaskRow> IssueTasksQuery(WarehouseIssueTaskFilter filter)
    {
        var tenantId = context.CurrentTenantId;
        var ready = context.Set<OrderPosition>()
            .AsNoTracking()
            .Where(position => position.TenantId == tenantId)
            .Where(OrderWarehousePositionRules.IsIssuePosition)
            .GroupBy(position => position.TaskId)
            .Select(group => new { TaskId = group.Key, Count = group.Count() });

        var tasks = context.Set<OrderTask>().AsNoTracking().Where(task => !task.IsReturn);
        if (filter.SchedulingDepartmentId is { } departmentId)
        {
            tasks = tasks.Where(task => task.SchedulingDepartmentId == departmentId);
        }

        if (filter.TaskNumber is { } taskNumber)
        {
            tasks = tasks.Where(task => task.Number == taskNumber);
        }

        var orders = context.Set<OrderEntry>().AsNoTracking();
        if (filter.OrderNumber is { } orderNumber)
        {
            orders = orders.Where(order => order.Number == orderNumber);
        }

        return
            from count in ready
            join task in tasks on count.TaskId equals task.Id
            join order in orders on task.OrderId equals order.Id
            orderby order.Number, task.Number, task.Id
            select new IssueTaskRow
            {
                TaskId = task.Id,
                OrderId = order.Id,
                OrderNumber = order.Number,
                TaskNumber = task.Number,
                DateFrom = task.DateFrom,
                DossierId = order.DossierId,
                CustomerId = order.CustomerId,
                OpenPositionCount = count.Count,
            };
    }

    /// <summary>Die auszulagernden Positionen einer Etappe, nach Reihenfolge.</summary>
    internal IQueryable<PositionRow> IssuePositionsQuery(Guid taskId)
    {
        var id = OrderTaskId.From(taskId);
        var positions = context.Set<OrderPosition>()
            .AsNoTracking()
            .Where(position => position.TaskId == id)
            .Where(OrderWarehousePositionRules.IsIssuePosition);
        return Positions(positions, context.Set<OrderTask>(), context.Set<OrderEntry>())
            .OrderBy(row => row.Sequence)
            .ThenBy(row => row.PositionId);
    }

    /// <summary>R-L31: Positionen für die Rücknahme einer Etappe oder des ganzen Auftrags.</summary>
    internal IQueryable<PositionRow> ReturnPositionsQuery(Guid orderId, Guid? taskId)
    {
        var order = OrderEntryId.From(orderId);
        var positions = context.Set<OrderPosition>()
            .AsNoTracking()
            .Where(position => position.OrderId == order)
            .Where(OrderWarehousePositionRules.IsReturnPosition);
        if (taskId is { } onlyTask)
        {
            var task = OrderTaskId.From(onlyTask);
            positions = positions.Where(position => position.TaskId == task);
        }

        return Positions(positions, context.Set<OrderTask>(), context.Set<OrderEntry>())
            .OrderBy(row => row.TaskNumber)
            .ThenBy(row => row.Sequence)
            .ThenBy(row => row.PositionId);
    }

    /// <summary>Positionen über den Primärschlüssel, auch gelöschte und solche gelöschter Etappen und Aufträge.</summary>
    internal IQueryable<PositionRow> PositionsByIdQuery(IReadOnlyCollection<Guid> positionIds)
    {
        var tenantId = context.CurrentTenantId;
        var wanted = positionIds.Distinct().Select(OrderPositionId.From).ToList();
        var positions = context.Set<OrderPosition>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(position => position.TenantId == tenantId && wanted.Contains(position.Id));
        var tasks = context.Set<OrderTask>().IgnoreQueryFilters().Where(task => task.TenantId == tenantId);
        var orders = context.Set<OrderEntry>().IgnoreQueryFilters().Where(order => order.TenantId == tenantId);
        return Positions(positions, tasks, orders);
    }

    /// <summary>Nicht gelöschte Etappe eines nicht gelöschten Auftrags zur Nummer.</summary>
    internal IQueryable<TaskRow> ActiveOrderTaskQuery(int orderNumber, int taskNumber) =>
        from task in context.Set<OrderTask>().AsNoTracking()
        join order in context.Set<OrderEntry>().AsNoTracking() on task.OrderId equals order.Id
        where order.Number == orderNumber && task.Number == taskNumber
        select new TaskRow
        {
            TaskId = task.Id,
            OrderId = order.Id,
            OrderNumber = order.Number,
            TaskNumber = task.Number,
            IsReturn = task.IsReturn,
            CustomerId = order.CustomerId,
            DepartmentId = order.DepartmentId,
            IsOrderDeleted = order.IsDeleted,
        };

    /// <summary>
    /// Nicht gelöschte Etappe eines gelöschten Auftrags zur Nummer. Die Bedingung <c>is_deleted = true</c>
    /// passt zum vorgeschlagenen Teilindex <c>(tenant_id, number) WHERE is_deleted = true</c> auf
    /// <c>orders</c> (Bericht); bis dahin liest sie nur, wenn kein nicht gelöschter Auftrag die Nummer trägt.
    /// </summary>
    internal IQueryable<TaskRow> DeletedOrderTaskQuery(int orderNumber, int taskNumber)
    {
        var tenantId = context.CurrentTenantId;
        return
            from task in context.Set<OrderTask>().AsNoTracking()
            join order in context.Set<OrderEntry>().IgnoreQueryFilters().AsNoTracking() on task.OrderId equals order.Id
            where order.TenantId == tenantId && order.IsDeleted && order.Number == orderNumber && task.Number == taskNumber
            orderby order.DeletedAt descending
            select new TaskRow
            {
                TaskId = task.Id,
                OrderId = order.Id,
                OrderNumber = order.Number,
                TaskNumber = task.Number,
                IsReturn = task.IsReturn,
                CustomerId = order.CustomerId,
                DepartmentId = order.DepartmentId,
                IsOrderDeleted = order.IsDeleted,
            };
    }

    /// <summary>
    /// Gelöschter Auftrag zur Nummer, auch ohne verbliebene Etappe (Lagerjournal mit Auftrags-Nr. allein, wie
    /// <c>SELECT TOP 1 intOrderID FROM tblOrder WHERE intOrderNo = …</c>): über (<c>tenant_id, number</c>) unter
    /// gelöschten, der zuletzt gelöschte zuerst, höchstens eine Zeile.
    /// </summary>
    internal IQueryable<DeletedOrderRow> DeletedOrderQuery(int orderNumber)
    {
        var tenantId = context.CurrentTenantId;
        return context.Set<OrderEntry>().IgnoreQueryFilters().AsNoTracking()
            .Where(order => order.TenantId == tenantId && order.IsDeleted && order.Number == orderNumber)
            .OrderByDescending(order => order.DeletedAt)
            .ThenBy(order => order.Id)
            .Select(order => new DeletedOrderRow(order.Id, order.Number))
            .Take(1);
    }

    /// <summary>Zeile der Suche nach einem gelöschten Auftrag.</summary>
    internal sealed record DeletedOrderRow(OrderEntryId Id, int Number);

    /// <summary>Nicht gelöschte Etappe zur Id mit ihrem Auftrag, auch einem gelöschten.</summary>
    internal IQueryable<TaskRow> TaskByIdQuery(Guid taskId)
    {
        var tenantId = context.CurrentTenantId;
        var id = OrderTaskId.From(taskId);
        return
            from task in context.Set<OrderTask>().AsNoTracking()
            join order in context.Set<OrderEntry>().IgnoreQueryFilters().AsNoTracking() on task.OrderId equals order.Id
            where task.Id == id && order.TenantId == tenantId
            select new TaskRow
            {
                TaskId = task.Id,
                OrderId = order.Id,
                OrderNumber = order.Number,
                TaskNumber = task.Number,
                IsReturn = task.IsReturn,
                CustomerId = order.CustomerId,
                DepartmentId = order.DepartmentId,
                IsOrderDeleted = order.IsDeleted,
            };
    }

    /// <summary>Schon erfasste Bewegungen über (<c>tenant_id, movement_id</c>), auch eine gelöschte Zeile.</summary>
    internal IQueryable<OrderWarehouseDelivery> RecordedDeliveriesQuery(IReadOnlyCollection<Guid> movementIds)
    {
        var tenantId = context.CurrentTenantId;
        var wanted = movementIds.Distinct().ToList();
        return context.Set<OrderWarehouseDelivery>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(delivery => delivery.TenantId == tenantId && wanted.Contains(delivery.MovementId));
    }

    /// <summary>R-L53: je Position eine Zeile, nach Auftrags-, Etappen- und Artikelnummer.</summary>
    internal IQueryable<DemandRow> DemandQuery(WarehouseDemandFilter filter)
    {
        var tenantId = context.CurrentTenantId;
        var from = filter.From;
        var to = filter.To;
        var departmentId = filter.DepartmentId;
        var tasks = context.Set<OrderTask>()
            .AsNoTracking()
            .Where(task => task.TenantId == tenantId && task.DateFrom >= from && task.DateFrom <= to);
        var positions = context.Set<OrderPosition>()
            .AsNoTracking()
            .Where(OrderWarehousePositionRules.IsDemandPosition(filter.GroupTypeNumber));
        return
            from task in tasks
            join position in positions on task.Id equals position.TaskId
            join order in context.Set<OrderEntry>().AsNoTracking() on task.OrderId equals order.Id
            where order.DepartmentId == departmentId
            orderby order.Number, task.Number, position.ItemNumber, position.Sequence, position.Id
            select new DemandRow
            {
                OrderId = order.Id,
                OrderNumber = order.Number,
                TaskId = task.Id,
                TaskNumber = task.Number,
                DateFrom = task.DateFrom,
                CustomerId = order.CustomerId,
                ItemId = position.ItemId,
                Quantity = position.Quantity,
            };
    }

    /// <summary>Positionen mit Etappe und Auftrag (innere Verbindungen über die Primärschlüssel).</summary>
    private static IQueryable<PositionRow> Positions(IQueryable<OrderPosition> positions, IQueryable<OrderTask> tasks, IQueryable<OrderEntry> orders) =>
        from position in positions
        join task in tasks.AsNoTracking() on position.TaskId equals task.Id
        join order in orders.AsNoTracking() on position.OrderId equals order.Id
        select new PositionRow
        {
            PositionId = position.Id,
            OrderId = order.Id,
            OrderNumber = order.Number,
            TaskId = task.Id,
            TaskNumber = task.Number,
            TaskIsReturn = task.IsReturn,
            ItemId = position.ItemId,
            GroupTypeNumber = position.GroupTypeNumber,
            IsWarehouseRent = position.IsWarehouseRent,
            Quantity = position.Quantity,
            DeliveredQuantity = position.DeliveredQuantity,
            Status = position.Status,
            CustomerId = order.CustomerId,
            IsDeleted = position.IsDeleted || task.IsDeleted || order.IsDeleted,
            Sequence = position.Sequence,
        };

    private static IReadOnlyList<WarehousePositionDto> ToDtos(IEnumerable<PositionRow> rows) =>
        rows.Select(row => new WarehousePositionDto(
                row.PositionId.Value,
                row.OrderId.Value,
                row.OrderNumber,
                row.TaskId.Value,
                row.TaskNumber,
                row.TaskIsReturn,
                row.ItemId,
                row.GroupTypeNumber,
                row.IsWarehouseRent,
                row.Quantity,
                row.DeliveredQuantity,
                row.Status,
                row.CustomerId,
                row.IsDeleted))
            .ToList();

    private static WarehouseTaskDto ToDto(TaskRow row) =>
        new(row.TaskId.Value, row.OrderId.Value, row.OrderNumber, row.TaskNumber, row.IsReturn, row.CustomerId, row.DepartmentId, row.IsOrderDeleted);

    internal sealed class IssueTaskRow
    {
        public OrderTaskId TaskId { get; init; }

        public OrderEntryId OrderId { get; init; }

        public int OrderNumber { get; init; }

        public int TaskNumber { get; init; }

        public DateOnly DateFrom { get; init; }

        public Guid? DossierId { get; init; }

        public Guid? CustomerId { get; init; }

        public int OpenPositionCount { get; init; }
    }

    internal sealed class PositionRow
    {
        public OrderPositionId PositionId { get; init; }

        public OrderEntryId OrderId { get; init; }

        public int OrderNumber { get; init; }

        public OrderTaskId TaskId { get; init; }

        public int TaskNumber { get; init; }

        public bool TaskIsReturn { get; init; }

        public Guid ItemId { get; init; }

        public int GroupTypeNumber { get; init; }

        public bool IsWarehouseRent { get; init; }

        public decimal Quantity { get; init; }

        public decimal DeliveredQuantity { get; init; }

        public int Status { get; init; }

        public Guid? CustomerId { get; init; }

        public bool IsDeleted { get; init; }

        public int Sequence { get; init; }
    }

    internal sealed class TaskRow
    {
        public OrderTaskId TaskId { get; init; }

        public OrderEntryId OrderId { get; init; }

        public int OrderNumber { get; init; }

        public int TaskNumber { get; init; }

        public bool IsReturn { get; init; }

        public Guid? CustomerId { get; init; }

        public Guid DepartmentId { get; init; }

        public bool IsOrderDeleted { get; init; }
    }

    internal sealed class DemandRow
    {
        public OrderEntryId OrderId { get; init; }

        public int OrderNumber { get; init; }

        public OrderTaskId TaskId { get; init; }

        public int TaskNumber { get; init; }

        public DateOnly DateFrom { get; init; }

        public Guid? CustomerId { get; init; }

        public Guid ItemId { get; init; }

        public decimal Quantity { get; init; }
    }
}
