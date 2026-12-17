using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Domain.Exceptions;
using Microsoft.Extensions.Logging;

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
    IWmsItemReader items,
    ILogger<WmsTaskDirectory> logger)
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
    /// <remarks>
    /// <para>
    /// Der Filter (nicht gelöscht, Lagerkunde) gilt vor der Grenze <see cref="WmsOrderLimits.MaxTasksPerPeriod"/>: Die
    /// Etappen werden je Block von Aufträgen gelesen, gefiltert und erst dann gezählt (Nachzug W6; vorher schnitt das
    /// Verzeichnis die ungefilterten Ids ab, und gelöschte Etappen verdrängten Treffer).
    /// </para>
    /// <para>
    /// Die Lageraufträge kommen jüngste zuerst (<c>OrderIdsQuery</c>); das Verzeichnis hört auf, sobald es mehr Treffer als
    /// die Grenze hat. Gibt es mehr Treffer, liefert es also genau die Grenze aus den neuesten Lageraufträgen (nach «Datum
    /// von» sortiert), nicht die frühesten Etappen insgesamt; die Aufrufer melden «Bitte Filter einschränken» (L12), dazu
    /// steht eine Warnung im Protokoll. Genau die Grenze und mehr Treffer sind für den Aufrufer nicht zu unterscheiden.
    /// </para>
    /// <para>
    /// Die neuen Ids mehrerer Blöcke werden gesammelt und erst ab <see cref="WmsOrderLimits.MaxPortIds"/> Etappen (bzw. am
    /// Ende) aufgelöst, damit Lagerkunden mit vielen Aufträgen und wenigen Etappen im Zeitraum nicht je Block drei
    /// Rundreisen (Leser, Port, Namen) kosten.
    /// </para>
    /// </remarks>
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
        if (orderIds.Count >= WmsOrderLimits.MaxOrdersPerClient)
        {
            logger.LogWarning(
                "Etappen im Zeitraum: Der Lagerkunde {ClientId} hat mindestens {Limit} Lageraufträge; ältere bleiben ungeprüft.",
                clientId,
                WmsOrderLimits.MaxOrdersPerClient);
        }

        var seen = new HashSet<Guid>();
        var pending = new List<Guid>();
        var found = new List<WmsTaskView>();
        foreach (var chunk in orderIds.Chunk(WmsOrderLimits.MaxPortIds))
        {
            var listed = await orderGateway.ListTaskIdsAsync(chunk, from, to, shownInSchedulingOnly, cancellationToken).ConfigureAwait(false);
            if (listed.Count >= WmsOrderLimits.MaxTasksPerPeriod)
            {
                // Der Auftrag liefert höchstens 2'000 Etappen je Aufruf (OrderWmsRules.MaxTaskIds); weitere fehlen.
                logger.LogWarning(
                    "Etappen im Zeitraum: Der Auftrag lieferte für {Orders} Aufträge des Lagerkunden {ClientId} die Höchstzahl von {Count} Etappen; weitere fehlen.",
                    chunk.Length,
                    clientId,
                    listed.Count);
            }

            pending.AddRange(listed.Where(seen.Add));
            if (pending.Count < WmsOrderLimits.MaxPortIds)
            {
                continue;
            }

            await ResolveListedAsync(pending, clientId, found, cancellationToken).ConfigureAwait(false);
            if (found.Count > WmsOrderLimits.MaxTasksPerPeriod)
            {
                break;
            }
        }

        if (pending.Count > 0)
        {
            await ResolveListedAsync(pending, clientId, found, cancellationToken).ConfigureAwait(false);
        }

        if (found.Count > WmsOrderLimits.MaxTasksPerPeriod)
        {
            logger.LogWarning(
                "Etappen im Zeitraum {From} bis {To}: Der Lagerkunde {ClientId} hat mehr als {Limit} Etappen; geliefert sind nur die aus den neuesten Lageraufträgen.",
                from,
                to,
                clientId,
                WmsOrderLimits.MaxTasksPerPeriod);
        }

        return found
            .OrderBy(view => view.DateFrom)
            .ThenBy(view => view.OrderNumber)
            .ThenBy(view => view.TaskNumber)
            .Take(WmsOrderLimits.MaxTasksPerPeriod)
            .ToList();
    }

    /// <summary>Löst die gesammelten Ids auf, behält die Treffer des Filters und leert die Sammlung.</summary>
    private async Task ResolveListedAsync(List<Guid> pending, Guid clientId, List<WmsTaskView> found, CancellationToken cancellationToken)
    {
        var views = await GetTasksAsync(pending, cancellationToken).ConfigureAwait(false);
        pending.Clear();
        found.AddRange(views.Where(view => IsListed(view, clientId)));
    }

    /// <summary>Filter von <see cref="ListTasksAsync"/>: nicht gelöscht und beim Lagerkunden.</summary>
    internal static bool IsListed(WmsTaskView view, Guid clientId) => !view.IsDeleted && view.ClientId == clientId;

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
                hints.GetValueOrDefault(row.ItemId) ?? [],
                row.Duration))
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
