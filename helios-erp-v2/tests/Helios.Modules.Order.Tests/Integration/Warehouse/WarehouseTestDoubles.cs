using FluentResults;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Integration.Warehouse;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Domain.Warehouse;
using Helios.Modules.Order.Tests.Orders;
using Helios.Shared.Application.Models;

namespace Helios.Modules.Order.Tests.Integration.Warehouse;

/// <summary>
/// Datenzugriff der Angebote an das Lager über die Speicher im Arbeitsspeicher. Welche Positionen eine
/// Liste umfasst, bestimmen dieselben Ausdrücke wie in der Datenbank (<see cref="OrderWarehousePositionRules"/>).
/// </summary>
internal sealed class MemoryWarehouseStore(
    InMemoryOrderEntryRepository orders,
    InMemoryOrderTaskRepository tasks,
    InMemoryOrderPositionRepository positions) : IOrderWarehouseStore
{
    private static readonly Func<OrderPosition, bool> IsIssue = OrderWarehousePositionRules.IsIssuePosition.Compile();

    private static readonly Func<OrderPosition, bool> IsReturn = OrderWarehousePositionRules.IsReturnPosition.Compile();

    /// <summary>Vorgemerkte (im echten Speicher: mit dem Befehl gespeicherte) Zeilen.</summary>
    public List<OrderWarehouseDelivery> Deliveries { get; } = [];

    public int LastDemandLimit { get; private set; }

    /// <summary>Wie oft der Befehl seine nicht gespeicherten Änderungen verworfen hat.</summary>
    public int DiscardCount { get; private set; }

    public Task<PagedResult<WarehouseIssueTaskDto>> ListIssueTasksAsync(WarehouseIssueTaskFilter filter, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var counts = positions.Visible.Where(IsIssue).GroupBy(position => position.TaskId).ToDictionary(group => group.Key, group => group.Count());
        var rows =
            (from task in tasks.Visible
             join order in orders.Visible on task.OrderId equals order.Id
             where counts.ContainsKey(task.Id)
                   && !task.IsReturn
                   && (filter.SchedulingDepartmentId is null || task.SchedulingDepartmentId == filter.SchedulingDepartmentId)
                   && (filter.OrderNumber is null || order.Number == filter.OrderNumber)
                   && (filter.TaskNumber is null || task.Number == filter.TaskNumber)
             orderby order.Number, task.Number
             select new WarehouseIssueTaskDto(task.Id.Value, order.Id.Value, order.Number, task.Number, task.DateFrom, order.DossierId, order.CustomerId, counts[task.Id]))
            .ToList();
        IReadOnlyList<WarehouseIssueTaskDto> items = rows.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return Task.FromResult(PagedResult<WarehouseIssueTaskDto>.Create(items, page, pageSize, rows.Count));
    }

    public Task<IReadOnlyList<WarehousePositionDto>> ListIssuePositionsAsync(Guid taskId, CancellationToken cancellationToken = default) =>
        Rows(positions.Visible.Where(position => position.TaskId.Value == taskId).Where(IsIssue), visibleOnly: true);

    public Task<WarehouseTaskDto?> FindTaskAsync(int orderNumber, int taskNumber, CancellationToken cancellationToken = default) =>
        Task.FromResult(
            (from task in tasks.Visible
             join order in orders.All on task.OrderId equals order.Id
             where order.Number == orderNumber && task.Number == taskNumber
             orderby order.IsDeleted
             select ToTask(task, order)).FirstOrDefault());

    public Task<WarehouseTaskDto?> GetTaskAsync(Guid taskId, CancellationToken cancellationToken = default) =>
        Task.FromResult(
            (from task in tasks.Visible
             join order in orders.All on task.OrderId equals order.Id
             where task.Id.Value == taskId
             select ToTask(task, order)).FirstOrDefault());

    public Task<IReadOnlyList<WarehousePositionDto>> ListReturnPositionsAsync(Guid orderId, Guid? taskId, CancellationToken cancellationToken = default) =>
        Rows(
            positions.Visible
                .Where(position => position.OrderId.Value == orderId && (taskId is null || position.TaskId.Value == taskId))
                .Where(IsReturn),
            visibleOnly: true);

    public Task<IReadOnlyList<WarehousePositionDto>> GetPositionsAsync(IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken = default) =>
        Rows(positions.All.Where(position => positionIds.Contains(position.Id.Value)), visibleOnly: false);

    public Task<IReadOnlyDictionary<Guid, Guid>> ListRecordedDeliveriesAsync(IReadOnlyCollection<Guid> movementIds, CancellationToken cancellationToken = default)
    {
        IReadOnlyDictionary<Guid, Guid> found = Deliveries
            .Where(delivery => movementIds.Contains(delivery.MovementId))
            .ToDictionary(delivery => delivery.MovementId, delivery => delivery.PositionId.Value);
        return Task.FromResult(found);
    }

    public Task AddDeliveryAsync(OrderWarehouseDelivery delivery, CancellationToken cancellationToken = default)
    {
        Deliveries.Add(delivery);
        return Task.CompletedTask;
    }

    public int DiscardUnsavedChanges()
    {
        DiscardCount++;
        return 0;
    }

    public Task<IReadOnlyList<WarehouseDemandRowDto>> ListDemandAsync(WarehouseDemandFilter filter, int limit, CancellationToken cancellationToken = default)
    {
        LastDemandLimit = limit;
        var isDemand = OrderWarehousePositionRules.IsDemandPosition(filter.GroupTypeNumber).Compile();
        IReadOnlyList<WarehouseDemandRowDto> rows =
            (from task in tasks.Visible
             join position in positions.Visible on task.Id equals position.TaskId
             join order in orders.Visible on task.OrderId equals order.Id
             where task.DateFrom >= filter.From && task.DateFrom <= filter.To && order.DepartmentId == filter.DepartmentId && isDemand(position)
             orderby order.Number, task.Number, position.ItemNumber, position.Sequence
             select new WarehouseDemandRowDto(order.Id.Value, order.Number, task.Id.Value, task.Number, task.DateFrom, order.CustomerId, position.ItemId, position.Quantity))
            .Take(limit)
            .ToList();
        return Task.FromResult(rows);
    }

    private static WarehouseTaskDto ToTask(OrderTask task, OrderEntry order) =>
        new(task.Id.Value, order.Id.Value, order.Number, task.Number, task.IsReturn, order.CustomerId, order.DepartmentId, order.IsDeleted);

    private Task<IReadOnlyList<WarehousePositionDto>> Rows(IEnumerable<OrderPosition> selected, bool visibleOnly)
    {
        IReadOnlyList<WarehousePositionDto> rows =
            (from position in selected
             join task in tasks.All on position.TaskId equals task.Id
             join order in orders.All on position.OrderId equals order.Id
             where !visibleOnly || (!task.IsDeleted && !order.IsDeleted)
             orderby task.Number, position.Sequence
             select new WarehousePositionDto(
                 position.Id.Value,
                 order.Id.Value,
                 order.Number,
                 task.Id.Value,
                 task.Number,
                 task.IsReturn,
                 position.ItemId,
                 position.GroupTypeNumber,
                 position.IsWarehouseRent,
                 position.Quantity,
                 position.DeliveredQuantity,
                 position.Status,
                 order.CustomerId,
                 position.IsDeleted || task.IsDeleted || order.IsDeleted))
            .ToList();
        return Task.FromResult(rows);
    }
}

/// <summary>Artikelkatalog mit Momentaufnahmen.</summary>
internal sealed class WarehouseItemCatalog : IItemCatalog
{
    public bool IsAvailable { get; set; } = true;

    public Dictionary<Guid, ItemSnapshot> Items { get; } = [];

    public ItemSnapshot Add(string number, int groupType = 1, bool isWarehouseRent = false, bool isDiscountAllowed = true)
    {
        var item = new ItemSnapshot(Guid.NewGuid(), number, "Ersatz " + number, groupType, isWarehouseRent, isDiscountAllowed, false, true, 1);
        Items[item.Id] = item;
        return item;
    }

    public Task<ItemSnapshot?> GetAsync(Guid itemId, string language, CancellationToken cancellationToken) =>
        Task.FromResult(Items.GetValueOrDefault(itemId));

    public Task<decimal> FindUnitPriceAsync(Guid itemId, DateOnly date, Guid? priceListId, CancellationToken cancellationToken) =>
        Task.FromResult(0m);
}

/// <summary>Preisfindung mit festen Preisen je Preisliste (leer = Standardpreisliste).</summary>
internal sealed class WarehousePriceSource : IOrderPriceSource
{
    public bool IsAvailable => true;

    public Dictionary<Guid, decimal> ByList { get; } = [];

    public decimal? Standard { get; set; }

    public List<OrderPriceRequest> Requests { get; } = [];

    /// <summary>Gesetzt: Die Preisfindung scheitert mit diesem Fehler.</summary>
    public IError? Failure { get; set; }

    public Task<Result<OrderPriceQuote>> FindPriceAsync(OrderPriceRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        if (Failure is { } failure)
        {
            return Task.FromResult(Result.Fail<OrderPriceQuote>(failure));
        }

        decimal? price = request.PriceListId is { } list && ByList.TryGetValue(list, out var listed) ? listed : Standard;
        return Task.FromResult(Result.Ok(price is { } found ? new OrderPriceQuote(true, found) : OrderPriceQuote.None));
    }
}
