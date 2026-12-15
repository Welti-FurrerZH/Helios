using Helios.Modules.Order.Application.Integration.Wms;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Domain.Wms;
using Helios.Modules.Order.Tests.Orders;

namespace Helios.Modules.Order.Tests.Integration.Wms;

/// <summary>Datenzugriff der Angebote an das WMS über die Speicher im Arbeitsspeicher, auch gelöschte Zeilen.</summary>
internal sealed class MemoryOrderWmsStore(
    InMemoryOrderEntryRepository orders,
    InMemoryOrderTaskRepository tasks,
    InMemoryOrderPositionRepository positions,
    InMemoryOrderTaskAddressRepository addresses) : IOrderWmsStore
{
    public List<OrderWarehouseRequest> Requests { get; } = [];

    public int? LastLimit { get; private set; }

    public Task<OrderWarehouseRequest?> FindRequestAsync(Guid requestId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Requests.FirstOrDefault(request => request.RequestId == requestId));

    public Task AddRequestAsync(OrderWarehouseRequest request, CancellationToken cancellationToken = default)
    {
        Requests.Add(request);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<WarehouseTaskInfoDto>> GetTasksAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<WarehouseTaskInfoDto> rows =
            (from task in tasks.All
             join order in orders.All on task.OrderId equals order.Id
             where taskIds.Contains(task.Id.Value)
             select new WarehouseTaskInfoDto(
                 task.Id.Value,
                 order.Id.Value,
                 order.Number,
                 task.Number,
                 task.Name,
                 task.DateFrom,
                 task.ShowInScheduling,
                 task.Status,
                 order.Title,
                 task.Volume,
                 task.Instructions,
                 order.CustomerId,
                 order.DossierId,
                 null,
                 addresses.Visible
                     .Where(address => address.TaskId == task.Id && address.Kind == OrderWmsRules.DeliveryAddressKind)
                     .OrderBy(address => address.SortOrder)
                     .Select(address => address.Name)
                     .FirstOrDefault() ?? string.Empty,
                 task.IsDeleted || order.IsDeleted)).ToList();
        return Task.FromResult(rows);
    }

    public Task<IReadOnlyList<WarehouseOrderHeadDto>> GetOrderHeadsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<WarehouseOrderHeadDto> rows = orders.All
            .Where(order => orderIds.Contains(order.Id.Value))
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
        return Task.FromResult(rows);
    }

    public Task<IReadOnlyList<Guid>> ListTaskIdsAsync(
        IReadOnlyCollection<Guid> orderIds,
        DateOnly from,
        DateOnly to,
        bool shownInSchedulingOnly,
        int limit,
        CancellationToken cancellationToken = default)
    {
        LastLimit = limit;
        IReadOnlyList<Guid> ids = tasks.Visible
            .Where(task => orderIds.Contains(task.OrderId.Value) && task.DateFrom >= from && task.DateFrom <= to)
            .Where(task => !shownInSchedulingOnly || task.ShowInScheduling)
            .OrderBy(task => task.OrderId.Value)
            .ThenBy(task => task.Number)
            .Take(limit)
            .Select(task => task.Id.Value)
            .ToList();
        return Task.FromResult(ids);
    }

    public Task<IReadOnlyList<WarehouseDeliveryPositionDto>> ListDeliveryPositionsAsync(Guid taskId, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<WarehouseDeliveryPositionDto> rows = positions.Visible
            .Where(position => position.TaskId.Value == taskId && OrderWmsRules.IsGoodsGroup(position.GroupTypeNumber))
            .OrderBy(position => position.Sequence)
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
        return Task.FromResult(rows);
    }
}

/// <summary>Erfundene Eingaben eines Lagerauftrags.</summary>
internal static class WmsOrderSample
{
    public static WarehouseTaskInput Task(DateOnly? dateFrom = null, DateOnly? dateTo = null, bool showInScheduling = true) =>
        new(
            "Auslagerung",
            dateFrom ?? new DateOnly(2026, 12, 2),
            dateTo,
            new TimeOnly(8, 0),
            new TimeOnly(10, 0),
            "Vormittag",
            "12 m3",
            "Rampe 3 benutzen",
            "Decken",
            "Karton",
            showInScheduling);

    public static WarehouseAddressInput Address(int kind, string name) =>
        new(kind, "Muster AG", name, "Anna", "Bahnhofstrasse 1", string.Empty, "8001", "Zürich", null, "044 000 00 00", string.Empty, string.Empty, "2. OG", "10 m", "ja", string.Empty);

    public static WarehouseOrderInput Order(
        IReadOnlyList<WarehouseServicePositionInput>? positions = null,
        IReadOnlyList<WarehouseAddressInput>? addresses = null,
        WarehouseTaskInput? task = null,
        string title = "Lagerauftrag Muster",
        Guid? customerAddressId = null) =>
        new(
            title,
            new DateOnly(2026, 11, 24),
            "PO-4711",
            customerAddressId,
            null,
            "Bitte vorher anrufen",
            task ?? Task(),
            addresses ?? [Address(OrderTaskAddressKinds.Loading, "Lager Dietlikon"), Address(OrderTaskAddressKinds.Unloading, "Empfang Muster")],
            positions ?? []);
}
