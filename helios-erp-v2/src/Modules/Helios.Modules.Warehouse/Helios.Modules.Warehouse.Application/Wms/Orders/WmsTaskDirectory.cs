using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Wms.Orders;

/// <summary>
/// Verzeichnis der Lageraufträge (<see cref="IWmsTaskDirectory"/>) und Zeilen aus dem Tracking (<see cref="IWmsOrderLines"/>):
/// WMS-Teil aus dem eigenen Leser, Angaben des Auftrags über den Port <see cref="IWmsOrderGateway"/> (je 200 Ids), Namen
/// der Sperrenden über <see cref="IWarehouseNames"/>. Ohne Auftrag (Port nicht verfügbar) fehlen die Etappen.
/// </summary>
public sealed class WmsTaskDirectory(
    IWmsOrderReader reader,
    IWmsOrderRepository orders,
    IWmsOrderGateway orderGateway,
    IWarehouseOrderGateway warehouseOrders,
    IWarehouseNames names,
    IWmsLocationCodes locationCodes,
    IWmsItemReader items)
    : IWmsTaskDirectory, IWmsOrderLines
{
    /// <inheritdoc />
    public async Task<WmsTaskView?> FindTaskAsync(int orderNumber, int taskNumber, CancellationToken cancellationToken)
    {
        if (!warehouseOrders.IsAvailable || orderNumber <= 0 || taskNumber <= 0)
        {
            return null;
        }

        var found = await warehouseOrders.FindTaskAsync(orderNumber, taskNumber, cancellationToken).ConfigureAwait(false);
        return found is null ? null : await GetTaskAsync(found.TaskId, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<WmsTaskView?> GetTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        taskId == Guid.Empty ? null : (await GetTasksAsync([taskId], cancellationToken).ConfigureAwait(false)).FirstOrDefault();

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsTaskView>> GetTasksAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        var ids = taskIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var parts = await reader.GetTaskPartsAsync(ids, cancellationToken).ConfigureAwait(false);
        return await ViewsAsync(parts, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsTaskView>> ListTasksAsync(
        Guid clientId,
        DateOnly from,
        DateOnly to,
        bool shownInSchedulingOnly,
        CancellationToken cancellationToken)
    {
        if (clientId == Guid.Empty || to < from || !orderGateway.IsAvailable)
        {
            return [];
        }

        var orderIds = await reader.ListOrderIdsAsync(clientId, WmsOrderLimits.MaxOrdersPerClient, cancellationToken).ConfigureAwait(false);
        var taskIds = new List<Guid>();
        foreach (var chunk in orderIds.Chunk(WmsOrderLimits.MaxPortIds))
        {
            taskIds.AddRange(await orderGateway.ListTaskIdsAsync(chunk, from, to, shownInSchedulingOnly, cancellationToken).ConfigureAwait(false));
            if (taskIds.Count >= WmsOrderLimits.MaxTasksPerPeriod)
            {
                break;
            }
        }

        var views = await GetTasksAsync(taskIds.Take(WmsOrderLimits.MaxTasksPerPeriod).ToList(), cancellationToken).ConfigureAwait(false);
        return views
            .Where(view => !view.IsDeleted && view.ClientId == clientId)
            .OrderBy(view => view.DateFrom)
            .ThenBy(view => view.OrderNumber)
            .ThenBy(view => view.TaskNumber)
            .ToList();
    }

    /// <inheritdoc />
    public Task<WmsOrderPartView?> GetOrderPartAsync(Guid orderId, CancellationToken cancellationToken) =>
        orderId == Guid.Empty ? Task.FromResult<WmsOrderPartView?>(null) : reader.GetOrderPartAsync(orderId, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsTaskLineView>> ListLinesAsync(Guid taskId, WmsDirection? direction, CancellationToken cancellationToken)
    {
        if (taskId == Guid.Empty)
        {
            return [];
        }

        var rows = await reader.ListLinesAsync(taskId, direction, cancellationToken).ConfigureAwait(false);
        return await LineViewsAsync(rows, withHints: false, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsLineTypeView>> ListLineTypesAsync(string language, CancellationToken cancellationToken)
    {
        var types = await orders.ListLineTypesAsync(cancellationToken).ConfigureAwait(false);
        return types
            .OrderBy(type => type.Number)
            .Select(type => new WmsLineTypeView(
                type.Number,
                type.Letter,
                WmsTranslations.Pick(type.TranslationsJson, language, "Name", type.Name),
                type.CausesIssue,
                type.CausesReceipt))
            .ToList();
    }

    /// <inheritdoc />
    public async Task<Result<Guid>> UpsertTrackedLineAsync(
        Guid taskId,
        WmsDirection direction,
        Guid itemId,
        decimal deliveredQuantity,
        CancellationToken cancellationToken)
    {
        if (taskId == Guid.Empty || itemId == Guid.Empty || deliveredQuantity < 0m)
        {
            return Result.Fail<Guid>(WmsErrors.Rule(WmsRuleNames.LineNotFound, "Etappe, Kundenartikel und Menge sind Pflicht."));
        }

        var order = await orders.GetByTaskAsync(taskId, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return Result.Fail<Guid>(WmsErrors.NotFound("Etappe", taskId));
        }

        var item = (await items.GetManyAsync([itemId], WmsValues.DefaultLanguage, cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        if (item is null || item.IsDeleted)
        {
            return Result.Fail<Guid>(WmsErrors.ItemNotFound(itemId));
        }

        if (item.ClientId != order.ClientId.Value)
        {
            return Result.Fail<Guid>(WmsErrors.Rule(WmsRuleNames.LineWrongClient, "Der Kundenartikel gehört nicht zum Lagerkunden des Auftrags."));
        }

        try
        {
            var typed = WmsItemId.From(itemId);
            var line = order.LinesOf(taskId, direction).FirstOrDefault(candidate => candidate.ItemId == typed)
                ?? order.AddLine(taskId, new WmsLineInput(typed, 0m, LineTypeOf(direction), string.Empty, 0m, null), isAdditional: true);
            order.SetDeliveredQuantity(line.Id, deliveredQuantity);
            orders.Update(order);
            return Result.Ok(line.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(WmsErrors.FromException(exception));
        }
    }

    /// <summary>Auftragsart der Richtung (1 Auslagern, 2 Einlagern).</summary>
    internal static int LineTypeOf(WmsDirection direction) =>
        direction == WmsDirection.Issue ? WmsLineTypes.Issue : WmsLineTypes.Receipt;

    /// <summary>Zeilen als Ansicht; mit Fachhinweisen aus dem Bestand (Auslagern, Gerät).</summary>
    internal async Task<IReadOnlyList<WmsTaskLineView>> LineViewsAsync(IReadOnlyList<WmsLineRow> rows, bool withHints, CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        var hints = withHints
            ? await HintsAsync(rows.Select(row => row.ItemId).Distinct().ToList(), cancellationToken).ConfigureAwait(false)
            : new Dictionary<Guid, IReadOnlyList<WmsLocationHint>>();
        return rows
            .Select(row => new WmsTaskLineView(
                row.LineId,
                row.TaskId,
                row.ItemId,
                row.ItemNumber,
                row.ItemName,
                row.HasSerialNumbers,
                row.HasAssetNumber,
                row.LineTypeNumber,
                row.Quantity,
                row.DeliveredQuantity,
                row.UnitPrice,
                row.Room,
                row.State,
                row.IsAdditional,
                hints.GetValueOrDefault(row.ItemId) ?? []))
            .ToList();
    }

    /// <summary>Die Etappen als Ansicht: Angaben des Auftrags über den Port, Namen der Sperrenden.</summary>
    internal async Task<IReadOnlyList<WmsTaskView>> ViewsAsync(IReadOnlyList<WmsTaskPart> parts, CancellationToken cancellationToken)
    {
        if (parts.Count == 0 || !orderGateway.IsAvailable)
        {
            return [];
        }

        var infos = new Dictionary<Guid, WmsTaskInfo>();
        foreach (var chunk in parts.Select(part => part.TaskId).Distinct().Chunk(WmsOrderLimits.MaxPortIds))
        {
            foreach (var info in await orderGateway.GetTasksAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                infos[info.TaskId] = info;
            }
        }

        var holders = parts.Where(part => part.LockedByUserId is not null).Select(part => part.LockedByUserId!.Value).Distinct().ToList();
        var userNames = holders.Count == 0 || !names.IsAvailable
            ? new Dictionary<Guid, string>()
            : (await names.GetUsersAsync(holders, cancellationToken).ConfigureAwait(false)).ToDictionary(user => user.Id, user => user.DisplayName);
        var views = new List<WmsTaskView>(parts.Count);
        foreach (var part in parts)
        {
            if (!infos.TryGetValue(part.TaskId, out var info))
            {
                continue;
            }

            views.Add(new WmsTaskView(
                info.TaskId,
                info.OrderId,
                info.OrderNumber,
                info.TaskNumber,
                info.TaskName,
                info.DateFrom,
                info.ShowInScheduling,
                info.Status,
                info.OrderTitle,
                info.Volume,
                info.Instructions,
                info.CustomerId,
                info.DossierId,
                info.DossierNumber,
                info.FirstDeliveryAddressName,
                info.IsDeleted,
                part.ClientId,
                part.ClientName,
                part.ClientBranchId,
                part.LockedByUserId,
                part.LockedByUserId is { } holder ? userNames.GetValueOrDefault(holder) ?? string.Empty : null,
                part.LockedDirection));
        }

        return views;
    }

    private async Task<Dictionary<Guid, IReadOnlyList<WmsLocationHint>>> HintsAsync(IReadOnlyList<Guid> itemIds, CancellationToken cancellationToken)
    {
        var stock = await reader.ListStockAsync(itemIds, WmsOrderLimits.MaxStockRows, cancellationToken).ConfigureAwait(false);
        if (stock.Count == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<WmsLocationHint>>();
        }

        var codes = await locationCodes.GetAsync(stock.Select(row => row.LocationId).Distinct().ToList(), cancellationToken).ConfigureAwait(false);
        return stock
            .GroupBy(row => row.ItemId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<WmsLocationHint>)group
                    .OrderByDescending(row => row.Quantity)
                    .Take(WmsOrderLimits.MaxHintsPerLine)
                    .Select(row => new WmsLocationHint(Code(codes, row.LocationId), row.Quantity))
                    .ToList());
    }

    private static string Code(IReadOnlyDictionary<Guid, WmsLocationCodeInfo> codes, Guid locationId) =>
        codes.TryGetValue(locationId, out var info)
            ? (info.Code.Length > 0 ? info.Code : info.Path)
            : string.Empty;
}
