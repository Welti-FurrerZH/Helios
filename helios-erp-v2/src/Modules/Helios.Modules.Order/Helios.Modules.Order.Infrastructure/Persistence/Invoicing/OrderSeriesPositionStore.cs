using Helios.Modules.Order.Application.Integration.Invoicing;
using Helios.Modules.Order.Domain.Orders;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Order.Infrastructure.Persistence.Invoicing;

/// <summary>
/// Datenzugriff des Angebots an die Serienfakturierung (<see cref="IOrderSeriesPositionStore"/>). Mandanten-
/// und Löschfilter sind im Modell hinterlegt und gelten für jede verbundene Tabelle: nicht gelöschte
/// Etappen bzw. Positionen nicht gelöschter Aufträge. Einen Statusfilter gibt es bewusst nicht.
/// </summary>
/// <remarks>
/// Beide Abfragen beginnen bei höchstens 200 Auftrags-Ids und laufen über vorhandene Indizes:
/// <c>order_tasks(order_id, number)</c> und <c>order_positions(order_id)</c>. Neue Indizes braucht es nicht.
/// Gelesen werden nur die Spalten, die die Serie braucht.
/// </remarks>
internal sealed class OrderSeriesPositionStore(OrderDbContext context) : IOrderSeriesPositionStore
{
    private IQueryable<OrderEntry> Orders => context.Set<OrderEntry>().AsNoTracking();

    private IQueryable<OrderTask> Tasks => context.Set<OrderTask>().AsNoTracking();

    private IQueryable<OrderPosition> Positions => context.Set<OrderPosition>().AsNoTracking();

    public async Task<IReadOnlyList<SeriesOrderTaskDto>> ListTasksAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(orderIds);
        if (orderIds.Count == 0)
        {
            return [];
        }

        var rows = await TasksOf(orderIds).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(row => new SeriesOrderTaskDto(row.TaskId.Value, row.OrderId.Value, row.Number)).ToList();
    }

    public async Task<IReadOnlyList<SeriesOrderPositionDto>> ListPositionsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(orderIds);
        if (orderIds.Count == 0)
        {
            return [];
        }

        var rows = await PositionsOf(orderIds).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows
            .Select(row => new SeriesOrderPositionDto(
                row.PositionId.Value,
                row.OrderId.Value,
                row.TaskId.Value,
                row.Sequence,
                row.ItemId,
                row.GroupTypeNumber,
                row.IsWarehouseRent,
                row.Quantity,
                row.UnitPrice,
                row.UnitPriceForeign,
                row.DiscountPercent,
                row.Status))
            .ToList();
    }

    // ---- Abfragen (auch für die Prüfung der erzeugten Anweisung) ---------------------------------

    /// <summary>Etappen dieser Aufträge; über den Index <c>order_tasks(order_id, number)</c>.</summary>
    internal IQueryable<TaskRow> TasksOf(IReadOnlyCollection<Guid> orderIds)
    {
        var wanted = orderIds.Distinct().Select(OrderEntryId.From).ToList();
        return
            from task in Tasks
            join order in Orders on task.OrderId equals order.Id
            where wanted.Contains(task.OrderId)
            orderby task.OrderId, task.Number
            select new TaskRow { TaskId = task.Id, OrderId = task.OrderId, Number = task.Number };
    }

    /// <summary>Positionen dieser Aufträge in jedem Status; über den Index <c>order_positions(order_id)</c>.</summary>
    internal IQueryable<PositionRow> PositionsOf(IReadOnlyCollection<Guid> orderIds)
    {
        var wanted = orderIds.Distinct().Select(OrderEntryId.From).ToList();
        return
            from position in Positions
            join order in Orders on position.OrderId equals order.Id
            where wanted.Contains(position.OrderId)
            orderby position.OrderId, position.TaskId, position.Sequence
            select new PositionRow
            {
                PositionId = position.Id,
                OrderId = position.OrderId,
                TaskId = position.TaskId,
                Sequence = position.Sequence,
                ItemId = position.ItemId,
                GroupTypeNumber = position.GroupTypeNumber,
                IsWarehouseRent = position.IsWarehouseRent,
                Quantity = position.Quantity,
                UnitPrice = position.UnitPrice,
                UnitPriceForeign = position.UnitPriceForeign,
                DiscountPercent = position.DiscountPercent,
                Status = position.Status,
            };
    }

    internal sealed class TaskRow
    {
        public OrderTaskId TaskId { get; init; }
        public OrderEntryId OrderId { get; init; }
        public int Number { get; init; }
    }

    internal sealed class PositionRow
    {
        public OrderPositionId PositionId { get; init; }
        public OrderEntryId OrderId { get; init; }
        public OrderTaskId TaskId { get; init; }
        public int Sequence { get; init; }
        public Guid ItemId { get; init; }
        public int GroupTypeNumber { get; init; }
        public bool IsWarehouseRent { get; init; }
        public decimal Quantity { get; init; }
        public decimal UnitPrice { get; init; }
        public decimal UnitPriceForeign { get; init; }
        public decimal DiscountPercent { get; init; }
        public int Status { get; init; }
    }
}
