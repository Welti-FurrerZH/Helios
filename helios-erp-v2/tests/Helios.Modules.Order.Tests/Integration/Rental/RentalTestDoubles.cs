using FluentResults;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Application.Integration.Rental;
using Helios.Modules.Order.Tests.Orders;

namespace Helios.Modules.Order.Tests.Integration.Rental;

/// <summary>Lesezugriff des Mietkontos über die Speicher im Arbeitsspeicher, auch gelöschte Zeilen.</summary>
internal sealed class MemoryRentalStore(
    InMemoryOrderEntryRepository orders,
    InMemoryOrderTaskRepository tasks,
    InMemoryOrderPositionRepository positions) : IOrderRentalStore
{
    public int PositionCalls { get; private set; }

    public Task<IReadOnlyList<RentalTaskReferenceDto>> ListTaskReferencesAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<RentalTaskReferenceDto> rows =
            (from task in tasks.All
             join order in orders.All on task.OrderId equals order.Id
             where taskIds.Contains(task.Id.Value)
             select new RentalTaskReferenceDto(
                 task.Id.Value,
                 order.Id.Value,
                 order.Number,
                 order.Title,
                 order.OrderDate,
                 order.DossierId,
                 order.CustomerId,
                 order.DepartmentId,
                 order.BranchId,
                 task.SchedulingDepartmentId,
                 task.Number,
                 task.DateFrom,
                 order.ResponsibleUserId,
                 order.IsDeleted,
                 task.IsDeleted)).ToList();
        return Task.FromResult(rows);
    }

    public Task<IReadOnlyList<RentalPositionRow>> ListPositionsAsync(IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken = default)
    {
        PositionCalls++;
        IReadOnlyList<RentalPositionRow> rows = positions.All
            .Where(position => positionIds.Contains(position.Id.Value))
            .Select(position => new RentalPositionRow(
                position.Id.Value,
                position.OrderId.Value,
                position.TaskId.Value,
                position.ItemId,
                position.UnitPrice,
                position.TotalAmount,
                position.Status,
                position.IsDeleted))
            .ToList();
        return Task.FromResult(rows);
    }
}

/// <summary>Artikelkatalog mit Momentaufnahmen; merkt sich die verlangte Sprache.</summary>
internal sealed class RentalItemCatalog : IItemCatalog
{
    public bool IsAvailable { get; set; } = true;

    public Dictionary<Guid, ItemSnapshot> Items { get; } = [];

    public List<string> Languages { get; } = [];

    public ItemSnapshot Add(string number = "V-200", int groupType = 1, bool isActive = true)
    {
        var item = new ItemSnapshot(Guid.NewGuid(), number, "Kauf " + number, groupType, false, true, false, isActive, 1);
        Items[item.Id] = item;
        return item;
    }

    public Task<ItemSnapshot?> GetAsync(Guid itemId, string language, CancellationToken cancellationToken)
    {
        Languages.Add(language);
        return Task.FromResult(Items.GetValueOrDefault(itemId));
    }

    public Task<decimal> FindUnitPriceAsync(Guid itemId, DateOnly date, Guid? priceListId, CancellationToken cancellationToken) =>
        Task.FromResult(0m);
}

/// <summary>Preisfindung des Auftrags mit festen Preisen je Preisliste (leer = Standardpreisliste).</summary>
internal sealed class RentalPriceSource : IOrderPriceSource
{
    public bool IsAvailable => true;

    public Dictionary<Guid, decimal> ByList { get; } = [];

    public decimal? Standard { get; set; }

    public List<OrderPriceRequest> Requests { get; } = [];

    public Task<Result<OrderPriceQuote>> FindPriceAsync(OrderPriceRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        decimal? price = request.PriceListId is { } list && ByList.TryGetValue(list, out var listed) ? listed : Standard;
        return Task.FromResult(Result.Ok(price is { } found ? new OrderPriceQuote(true, found) : OrderPriceQuote.None));
    }
}

/// <summary>Offene Güter im Mietkonto mit fester Antwort.</summary>
internal sealed class TestOrderRentGoods(bool? answer) : IOrderRentGoods
{
    public bool IsAvailable => true;

    public List<Guid> Calls { get; } = [];

    public Task<bool?> HasOpenGoodsAsync(Guid orderId, CancellationToken cancellationToken)
    {
        Calls.Add(orderId);
        return Task.FromResult(answer);
    }
}
