using Helios.Modules.Order.Application.Integration.Wms;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Domain.Wms;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Order.Infrastructure.Persistence.Wms;

/// <summary>
/// Datenzugriff der Angebote an das WMS (<see cref="IOrderWmsStore"/>). Ohne ausdrückliche Angabe gelten
/// die Filter des Modells (Mandant, nicht gelöscht); wer gelöschte Zeilen liest, umgeht sie und schränkt
/// den Mandanten selbst ein.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Anfrage: eindeutiger Index (<c>tenant_id, request_id</c>) auf <c>order_warehouse_requests</c>.</item>
/// <item>Etappen und Aufträge: Primärschlüssel (höchstens 200 Ids); die erste Lieferadresse über den Index
/// (<c>task_id, sort_order</c>) auf <c>order_task_addresses</c>, eine Zeile je Etappe.</item>
/// <item>Etappen der Aufträge: Index (<c>order_id, number</c>) auf <c>order_tasks</c>, höchstens 200 Aufträge und
/// eine Höchstzahl Ids.</item>
/// <item>Positionen einer Etappe: Index auf <c>task_id</c>.</item>
/// </list>
/// </remarks>
internal sealed class OrderWmsStore(OrderDbContext context) : IOrderWmsStore
{
    public Task<OrderWarehouseRequest?> FindRequestAsync(Guid requestId, CancellationToken cancellationToken = default) =>
        RequestQuery(requestId).FirstOrDefaultAsync(cancellationToken);

    public async Task AddRequestAsync(OrderWarehouseRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await context.Set<OrderWarehouseRequest>().AddAsync(request, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<WarehouseTaskInfoDto>> GetTasksAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        if (taskIds.Count == 0)
        {
            return [];
        }

        var rows = await TasksQuery(taskIds).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows
            .Select(row => new WarehouseTaskInfoDto(
                row.TaskId.Value,
                row.OrderId.Value,
                row.OrderNumber,
                row.TaskNumber,
                row.TaskName,
                row.DateFrom,
                row.ShowInScheduling,
                row.Status,
                row.OrderTitle,
                row.Volume,
                row.Instructions,
                row.CustomerId,
                row.DossierId,
                null,
                row.FirstDeliveryAddressName ?? string.Empty,
                row.IsDeleted))
            .ToList();
    }

    public async Task<IReadOnlyList<WarehouseOrderHeadDto>> GetOrderHeadsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(orderIds);
        if (orderIds.Count == 0)
        {
            return [];
        }

        var rows = await OrderHeadsQuery(orderIds).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows
            .Select(order => new WarehouseOrderHeadDto(
                order.Id.Value,
                order.Number,
                order.DossierId,
                null,
                order.DepartmentId,
                order.BranchId,
                order.CustomerId,
                order.CustomerAddressId,
                order.Title,
                order.CustomerReference,
                order.OrderDate,
                order.ResponsibleUserId,
                order.AccountManagerUserId,
                order.IsDeleted))
            .ToList();
    }

    public async Task<IReadOnlyList<Guid>> ListTaskIdsAsync(
        IReadOnlyCollection<Guid> orderIds,
        DateOnly from,
        DateOnly to,
        bool shownInSchedulingOnly,
        int limit,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(orderIds);
        if (orderIds.Count == 0)
        {
            return [];
        }

        var ids = await TaskIdsQuery(orderIds, from, to, shownInSchedulingOnly)
            .Take(Math.Max(1, limit))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return ids.Select(id => id.Value).ToList();
    }

    public async Task<IReadOnlyList<WarehouseDeliveryPositionDto>> ListDeliveryPositionsAsync(Guid taskId, CancellationToken cancellationToken = default)
    {
        var rows = await DeliveryPositionsQuery(taskId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows
            .Select(position => new WarehouseDeliveryPositionDto(
                position.Id.Value,
                position.TaskId.Value,
                position.ItemId,
                position.ItemNumber,
                position.ItemName,
                position.Quantity,
                position.DeliveredQuantity,
                position.OrderTypeNumber,
                position.Room,
                position.GroupTypeNumber,
                position.IsWarehouseRent,
                position.IsDeleted))
            .ToList();
    }

    // ---- Abfragen (auch für die Prüfung der erzeugten Anweisung) ---------------------------------

    /// <summary>Die Anfrage über (<c>tenant_id, request_id</c>), auch eine gelöschte Zeile.</summary>
    internal IQueryable<OrderWarehouseRequest> RequestQuery(Guid requestId)
    {
        var tenantId = context.CurrentTenantId;
        return context.Set<OrderWarehouseRequest>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(request => request.TenantId == tenantId && request.RequestId == requestId);
    }

    /// <summary>Etappen über den Primärschlüssel, auch gelöschte und solche gelöschter Aufträge.</summary>
    internal IQueryable<TaskRow> TasksQuery(IReadOnlyCollection<Guid> taskIds)
    {
        var tenantId = context.CurrentTenantId;
        var wanted = taskIds.Distinct().Select(OrderTaskId.From).ToList();
        var addresses = context.Set<OrderTaskAddress>().AsNoTracking();
        return
            from task in context.Set<OrderTask>().IgnoreQueryFilters().AsNoTracking()
            join order in context.Set<OrderEntry>().IgnoreQueryFilters().AsNoTracking() on task.OrderId equals order.Id
            where task.TenantId == tenantId && order.TenantId == tenantId && wanted.Contains(task.Id)
            select new TaskRow
            {
                TaskId = task.Id,
                OrderId = order.Id,
                OrderNumber = order.Number,
                TaskNumber = task.Number,
                TaskName = task.Name,
                DateFrom = task.DateFrom,
                ShowInScheduling = task.ShowInScheduling,
                Status = task.Status,
                OrderTitle = order.Title,
                Volume = task.Volume,
                Instructions = task.Instructions,
                CustomerId = order.CustomerId,
                DossierId = order.DossierId,
                FirstDeliveryAddressName = addresses
                    .Where(address => address.TaskId == task.Id && address.Kind == OrderWmsRules.DeliveryAddressKind)
                    .OrderBy(address => address.SortOrder)
                    .ThenBy(address => address.Id)
                    .Select(address => address.Name)
                    .FirstOrDefault(),
                IsDeleted = task.IsDeleted || order.IsDeleted,
            };
    }

    /// <summary>Aufträge über den Primärschlüssel, auch gelöschte.</summary>
    internal IQueryable<OrderEntry> OrderHeadsQuery(IReadOnlyCollection<Guid> orderIds)
    {
        var tenantId = context.CurrentTenantId;
        var wanted = orderIds.Distinct().Select(OrderEntryId.From).ToList();
        return context.Set<OrderEntry>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(order => order.TenantId == tenantId && wanted.Contains(order.Id));
    }

    /// <summary>
    /// Nicht gelöschte Etappen nicht gelöschter Aufträge im Zeitraum, nach Auftrag und Nummer. Der Auftrag wird über seinen
    /// Primärschlüssel geprüft (Filter des Modells: Mandant, nicht gelöscht): Etappen eines gelöschten Auftrags gehören
    /// nicht mehr in Stapel und Tracking, auch wenn die Etappe selbst nicht als gelöscht markiert ist.
    /// </summary>
    internal IQueryable<OrderTaskId> TaskIdsQuery(IReadOnlyCollection<Guid> orderIds, DateOnly from, DateOnly to, bool shownInSchedulingOnly)
    {
        var wanted = orderIds.Distinct().Select(OrderEntryId.From).ToList();
        var tasks = context.Set<OrderTask>()
            .AsNoTracking()
            .Where(task => wanted.Contains(task.OrderId) && task.DateFrom >= from && task.DateFrom <= to
                && context.Set<OrderEntry>().Any(order => order.Id == task.OrderId));
        if (shownInSchedulingOnly)
        {
            tasks = tasks.Where(task => task.ShowInScheduling);
        }

        return tasks
            .OrderBy(task => task.OrderId)
            .ThenBy(task => task.Number)
            .ThenBy(task => task.Id)
            .Select(task => task.Id);
    }

    /// <summary>
    /// WR-59, WR-60: nicht gelöschte Positionen der Etappe, Gruppenart 1 oder 3, auch Lagermiete (der
    /// Lieferschein lässt sie über das Kennzeichen weg), nach Reihenfolge.
    /// </summary>
    internal IQueryable<OrderPosition> DeliveryPositionsQuery(Guid taskId)
    {
        var id = OrderTaskId.From(taskId);
        return context.Set<OrderPosition>()
            .AsNoTracking()
            .Where(position => position.TaskId == id
                && (position.GroupTypeNumber == OrderWmsRules.SalesGroupType || position.GroupTypeNumber == OrderWmsRules.RentGroupType))
            .OrderBy(position => position.Sequence)
            .ThenBy(position => position.Id);
    }

    internal sealed class TaskRow
    {
        public OrderTaskId TaskId { get; init; }

        public OrderEntryId OrderId { get; init; }

        public int OrderNumber { get; init; }

        public int TaskNumber { get; init; }

        public string TaskName { get; init; } = string.Empty;

        public DateOnly DateFrom { get; init; }

        public bool ShowInScheduling { get; init; }

        public int Status { get; init; }

        public string OrderTitle { get; init; } = string.Empty;

        public string Volume { get; init; } = string.Empty;

        public string Instructions { get; init; } = string.Empty;

        public Guid? CustomerId { get; init; }

        public Guid? DossierId { get; init; }

        public string? FirstDeliveryAddressName { get; init; }

        public bool IsDeleted { get; init; }
    }
}
