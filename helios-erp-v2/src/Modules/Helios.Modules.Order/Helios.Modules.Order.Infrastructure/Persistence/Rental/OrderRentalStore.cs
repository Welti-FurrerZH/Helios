using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Application.Integration.Rental;
using Helios.Modules.Order.Domain.Orders;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Order.Infrastructure.Persistence.Rental;

/// <summary>
/// Datenzugriff der Angebote an das Mietkonto (<see cref="IOrderRentalStore"/>). Liest auch gelöschte
/// Zeilen und umgeht deshalb die Filter des Modells; der Mandant wird ausdrücklich eingeschränkt.
/// </summary>
/// <remarks>
/// Beide Abfragen beginnen bei höchstens 200 Ids über den Primärschlüssel (<c>order_tasks.id</c>,
/// <c>order_positions.id</c>) und verbinden den Auftrag über seinen Primärschlüssel. Neue Indizes
/// braucht es nicht. Gelesen werden nur die Spalten der Antwort.
/// </remarks>
internal sealed class OrderRentalStore(OrderDbContext context) : IOrderRentalStore
{
    public async Task<IReadOnlyList<RentalTaskReferenceDto>> ListTaskReferencesAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        if (taskIds.Count == 0)
        {
            return [];
        }

        var rows = await TaskReferencesQuery(taskIds).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows
            .Select(row => new RentalTaskReferenceDto(
                row.TaskId.Value,
                row.OrderId.Value,
                row.OrderNumber,
                row.OrderTitle,
                row.OrderDate,
                row.DossierId,
                row.CustomerId,
                row.DepartmentId,
                row.BranchId,
                row.SchedulingDepartmentId,
                row.TaskNumber,
                row.TaskDateFrom,
                row.ResponsibleUserId,
                row.IsOrderDeleted,
                row.IsTaskDeleted))
            .ToList();
    }

    public async Task<IReadOnlyList<RentalPositionRow>> ListPositionsAsync(IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(positionIds);
        if (positionIds.Count == 0)
        {
            return [];
        }

        var rows = await PositionsQuery(positionIds).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows
            .Select(row => new RentalPositionRow(
                row.PositionId.Value,
                row.OrderId.Value,
                row.TaskId.Value,
                row.ItemId,
                row.UnitPrice,
                row.TotalAmount,
                row.Status,
                row.IsDeleted))
            .ToList();
    }

    // ---- Abfragen (auch für die Prüfung der erzeugten Anweisung) ---------------------------------

    /// <summary>Etappen mit ihrem Auftrag, auch gelöschte, über die Primärschlüssel.</summary>
    internal IQueryable<TaskReferenceRow> TaskReferencesQuery(IReadOnlyCollection<Guid> taskIds)
    {
        var tenantId = context.CurrentTenantId;
        var wanted = taskIds.Distinct().Select(OrderTaskId.From).ToList();
        var tasks = context.Set<OrderTask>().IgnoreQueryFilters().AsNoTracking();
        var orders = context.Set<OrderEntry>().IgnoreQueryFilters().AsNoTracking();
        return
            from task in tasks
            join order in orders on task.OrderId equals order.Id
            where task.TenantId == tenantId && order.TenantId == tenantId && wanted.Contains(task.Id)
            select new TaskReferenceRow
            {
                TaskId = task.Id,
                OrderId = order.Id,
                OrderNumber = order.Number,
                OrderTitle = order.Title,
                OrderDate = order.OrderDate,
                DossierId = order.DossierId,
                CustomerId = order.CustomerId,
                DepartmentId = order.DepartmentId,
                BranchId = order.BranchId,
                SchedulingDepartmentId = task.SchedulingDepartmentId,
                TaskNumber = task.Number,
                TaskDateFrom = task.DateFrom,
                ResponsibleUserId = order.ResponsibleUserId,
                IsOrderDeleted = order.IsDeleted,
                IsTaskDeleted = task.IsDeleted,
            };
    }

    /// <summary>Positionen, auch gelöschte, über den Primärschlüssel.</summary>
    internal IQueryable<PositionRow> PositionsQuery(IReadOnlyCollection<Guid> positionIds)
    {
        var tenantId = context.CurrentTenantId;
        var wanted = positionIds.Distinct().Select(OrderPositionId.From).ToList();
        return context.Set<OrderPosition>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(position => position.TenantId == tenantId && wanted.Contains(position.Id))
            .Select(position => new PositionRow
            {
                PositionId = position.Id,
                OrderId = position.OrderId,
                TaskId = position.TaskId,
                ItemId = position.ItemId,
                UnitPrice = position.UnitPrice,
                TotalAmount = position.TotalAmount,
                Status = position.Status,
                IsDeleted = position.IsDeleted,
            });
    }

    internal sealed class TaskReferenceRow
    {
        public OrderTaskId TaskId { get; init; }

        public OrderEntryId OrderId { get; init; }

        public int OrderNumber { get; init; }

        public string OrderTitle { get; init; } = string.Empty;

        public DateOnly OrderDate { get; init; }

        public Guid? DossierId { get; init; }

        public Guid? CustomerId { get; init; }

        public Guid DepartmentId { get; init; }

        public Guid? BranchId { get; init; }

        public Guid? SchedulingDepartmentId { get; init; }

        public int TaskNumber { get; init; }

        public DateOnly TaskDateFrom { get; init; }

        public Guid? ResponsibleUserId { get; init; }

        public bool IsOrderDeleted { get; init; }

        public bool IsTaskDeleted { get; init; }
    }

    internal sealed class PositionRow
    {
        public OrderPositionId PositionId { get; init; }

        public OrderEntryId OrderId { get; init; }

        public OrderTaskId TaskId { get; init; }

        public Guid ItemId { get; init; }

        public decimal UnitPrice { get; init; }

        public decimal TotalAmount { get; init; }

        public int Status { get; init; }

        public bool IsDeleted { get; init; }
    }
}
