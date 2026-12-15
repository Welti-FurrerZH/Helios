using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Orders;

/// <summary>
/// Leser der Lageraufträge über <see cref="WarehouseDbContext"/> ohne Verfolgung. Gelöschte Aufträge und fremde Mandanten
/// blendet der Filter des Kontexts aus (Zeilen und Etappen über ihren Auftrag). Jede Abfrage ist begrenzt und läuft über
/// einen Index: <c>wms_tasks (tenant_id, task_id)</c>, <c>wms_tasks (tenant_id, locked_by_user_id)</c>,
/// <c>wms_orders (tenant_id, order_id)</c>, <c>wms_orders (tenant_id, client_id)</c>, <c>wms_order_lines (task_id, sequence)</c>,
/// <c>stock_balances (tenant_id, item_id)</c>, <c>wms_task_documents (tenant_id, order_id)</c>.
/// </summary>
internal sealed class WmsOrderReader(WarehouseDbContext context) : IWmsOrderReader
{
    /// <summary>Fluchtzeichen der <c>LIKE</c>-Muster.</summary>
    internal const string LikeEscape = "\\";

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsTaskPart>> GetTaskPartsAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        var result = new List<WmsTaskPart>();
        foreach (var chunk in taskIds.Where(id => id != Guid.Empty).Distinct().Chunk(WmsOrderLimits.ReaderChunk))
        {
            var rows = await TaskPartsQuery(context.Set<WmsTask>(), context.Set<WmsOrder>(), context.Set<WmsClient>(), chunk)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            result.AddRange(rows.Select(row => new WmsTaskPart(
                row.TaskId,
                row.OrderId,
                row.WmsOrderId.Value,
                row.ClientId.Value,
                row.ClientName,
                row.ClientBranchId?.Value,
                row.LockedByUserId,
                row.LockedDirection,
                row.LockedAt,
                row.ClosedAt)));
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<WmsOrderPartView?> GetOrderPartAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var row = await OrderPartQuery(context.Set<WmsOrder>(), context.Set<WmsClient>(), orderId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (row is null)
        {
            return null;
        }

        var taskIds = await context.Set<WmsTask>()
            .AsNoTracking()
            .Where(task => task.WmsOrderId == row.Id)
            .OrderBy(task => task.CreatedAt)
            .Select(task => task.TaskId)
            .Take(WmsOrderLimits.ReaderChunk)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new WmsOrderPartView(
            row.Id.Value,
            row.OrderId,
            row.ClientId.Value,
            row.ClientName,
            row.ClientBranchId?.Value,
            row.Source,
            row.RequestId,
            row.PortalAccountId,
            row.LegacyOrderUserId,
            taskIds);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsLineRow>> ListLinesAsync(Guid taskId, WmsDirection? direction, CancellationToken cancellationToken)
    {
        var rows = await LinesQuery(context.Set<WmsOrderLine>(), context.Set<WmsOrder>(), context.Set<WmsItem>(), taskId, direction)
            .Take(WmsOrderLimits.MaxLinesPerTask)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.Select(row => new WmsLineRow(
            row.LineId.Value,
            row.TaskId,
            row.Sequence,
            row.ItemId.Value,
            row.ItemNumber ?? string.Empty,
            row.ItemName ?? string.Empty,
            row.HasSerialNumbers ?? false,
            row.HasAssetNumber ?? false,
            row.LineTypeNumber,
            row.Quantity,
            row.DeliveredQuantity,
            row.UnitPrice,
            row.Duration,
            row.Room,
            row.State,
            row.IsAdditional)).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsOpenTask>> ListOpenTasksAsync(
        WmsDirection direction,
        IReadOnlyCollection<Guid> clientIds,
        int limit,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(clientIds);
        var ids = clientIds.Where(id => id != Guid.Empty).Distinct().Take(WmsOrderLimits.ReaderChunk).Select(WmsClientId.From).ToArray();
        if (ids.Length == 0 || limit <= 0)
        {
            return [];
        }

        var rows = await OpenTasksQuery(context.Set<WmsTask>(), context.Set<WmsOrder>(), context.Set<WmsOrderLine>(), ids, direction)
            .Take(limit)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.Select(row => new WmsOpenTask(row.TaskId, row.OrderId)).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> ListLockedTaskIdsAsync(Guid userId, int limit, CancellationToken cancellationToken) =>
        userId == Guid.Empty || limit <= 0
            ? []
            : await LockedTaskIdsQuery(context.Set<WmsTask>(), context.Set<WmsOrder>(), userId)
                .Take(limit)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> ListClientIdsByOrderGroupAsync(string orderGroup, int limit, CancellationToken cancellationToken)
    {
        var group = (orderGroup ?? string.Empty).Trim();
        if (group.Length == 0 || limit <= 0)
        {
            return [];
        }

        var rows = await ClientsByOrderGroupQuery(context.Set<WmsClient>(), group)
            .Take(limit)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.Select(id => id.Value).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsTaskDocumentInfo>> ListDocumentsAsync(Guid orderId, int limit, CancellationToken cancellationToken)
    {
        if (orderId == Guid.Empty || limit <= 0)
        {
            return [];
        }

        var rows = await DocumentsQuery(context.Set<WmsTaskDocument>(), context.Set<WmsFile>(), orderId)
            .Take(limit)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.Select(row => new WmsTaskDocumentInfo(
            row.Id,
            row.OrderId,
            row.TaskId,
            row.Kind,
            row.FileName,
            row.ContentType ?? string.Empty,
            row.SizeBytes ?? 0L,
            row.CreatedAt)).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> ListOrderIdsAsync(Guid clientId, int limit, CancellationToken cancellationToken) =>
        clientId == Guid.Empty || limit <= 0
            ? []
            : await OrderIdsQuery(context.Set<WmsOrder>(), clientId)
                .Take(limit)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsItemStockRow>> ListStockAsync(IReadOnlyCollection<Guid> itemIds, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        var result = new List<WmsItemStockRow>();
        foreach (var chunk in itemIds.Where(id => id != Guid.Empty).Distinct().Chunk(WmsOrderLimits.ReaderChunk))
        {
            if (result.Count >= limit)
            {
                break;
            }

            var rows = await StockQuery(context.Set<StockBalance>(), chunk)
                .Take(limit - result.Count)
                .Select(balance => new { balance.ItemId, balance.LocationId, balance.Quantity })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            result.AddRange(rows.Select(row => new WmsItemStockRow(row.ItemId, row.LocationId.Value, row.Quantity)));
        }

        return result;
    }

    /// <summary>WMS-Teil der Etappen mit Auftrag und Lagerkunde (Index <c>wms_tasks.task_id</c>).</summary>
    internal static IQueryable<TaskPartRow> TaskPartsQuery(IQueryable<WmsTask> tasks, IQueryable<WmsOrder> orders, IQueryable<WmsClient> clients, Guid[] taskIds) =>
        from task in tasks.AsNoTracking()
        join order in orders.AsNoTracking() on task.WmsOrderId equals order.Id
        join client in clients.AsNoTracking() on order.ClientId equals client.Id
        where taskIds.Contains(task.TaskId)
        select new TaskPartRow
        {
            TaskId = task.TaskId,
            OrderId = order.OrderId,
            WmsOrderId = order.Id,
            ClientId = order.ClientId,
            ClientName = client.Name,
            ClientBranchId = order.ClientBranchId,
            LockedByUserId = task.LockedByUserId,
            LockedDirection = task.LockedDirection,
            LockedAt = task.LockedAt,
            ClosedAt = task.ClosedAt,
        };

    /// <summary>WMS-Teil eines Auftrags (Index <c>wms_orders.order_id</c>).</summary>
    internal static IQueryable<OrderPartRow> OrderPartQuery(IQueryable<WmsOrder> orders, IQueryable<WmsClient> clients, Guid orderId) =>
        from order in orders.AsNoTracking()
        join client in clients.AsNoTracking() on order.ClientId equals client.Id
        where order.OrderId == orderId
        select new OrderPartRow
        {
            Id = order.Id,
            OrderId = order.OrderId,
            ClientId = order.ClientId,
            ClientName = client.Name,
            ClientBranchId = order.ClientBranchId,
            Source = order.Source,
            RequestId = order.RequestId,
            PortalAccountId = order.PortalAccountId,
            LegacyOrderUserId = order.LegacyOrderUserId,
        };

    /// <summary>Zeilen der Etappe nicht gelöschter Aufträge mit Artikel, nach Reihenfolge (Index <c>(task_id, sequence)</c>).</summary>
    internal static IQueryable<LineRowData> LinesQuery(
        IQueryable<WmsOrderLine> lines,
        IQueryable<WmsOrder> orders,
        IQueryable<WmsItem> items,
        Guid taskId,
        WmsDirection? direction)
    {
        var orderIds = orders.AsNoTracking().Select(order => order.Id);
        var filtered = lines.AsNoTracking().Where(line => line.TaskId == taskId && orderIds.Contains(line.WmsOrderId));
        if (direction is { } wanted)
        {
            var lineType = wanted == WmsDirection.Issue ? WmsLineTypes.Issue : WmsLineTypes.Receipt;
            filtered = filtered.Where(line => line.LineTypeNumber == lineType);
        }

        return from line in filtered
               join item in items.AsNoTracking() on line.ItemId equals item.Id into found
               from item in found.DefaultIfEmpty()
               orderby line.Sequence, line.Id
               select new LineRowData
               {
                   LineId = line.Id,
                   TaskId = line.TaskId,
                   Sequence = line.Sequence,
                   ItemId = line.ItemId,
                   ItemNumber = item == null ? null : item.Number,
                   ItemName = item == null ? null : item.Name,
                   HasSerialNumbers = item == null ? null : item.HasSerialNumbers,
                   HasAssetNumber = item == null ? null : item.HasAssetNumber,
                   LineTypeNumber = line.LineTypeNumber,
                   Quantity = line.Quantity,
                   DeliveredQuantity = line.DeliveredQuantity,
                   UnitPrice = line.UnitPrice,
                   Duration = line.Duration,
                   Room = line.Room,
                   State = line.ProcessingState,
                   IsAdditional = line.IsAdditional,
               };
    }

    /// <summary>
    /// Freie, nicht abgeschlossene Etappen der Lagerkunden mit Zeilen der Richtung im Stand &lt; 25 (WR-52) und ihr Auftrag
    /// (Index <c>wms_orders (tenant_id, client_id)</c>, <c>wms_order_lines (task_id, sequence)</c>). Das Datumsfenster prüft
    /// der Aufrufer über den Auftrag, bevor er kürzt; die Reihenfolge dient nur der festen Grenze.
    /// </summary>
    internal static IQueryable<OpenTaskRow> OpenTasksQuery(
        IQueryable<WmsTask> tasks,
        IQueryable<WmsOrder> orders,
        IQueryable<WmsOrderLine> lines,
        WmsClientId[] clientIds,
        WmsDirection direction)
    {
        var lineType = direction == WmsDirection.Issue ? WmsLineTypes.Issue : WmsLineTypes.Receipt;
        return from task in tasks.AsNoTracking()
               join order in orders.AsNoTracking() on task.WmsOrderId equals order.Id
               where clientIds.Contains(order.ClientId)
                   && task.LockedByUserId == null
                   && task.ClosedAt == null
                   && lines.Any(line => line.TaskId == task.TaskId
                       && line.LineTypeNumber == lineType
                       && line.ProcessingState < WmsProcessingState.Completed)
               orderby task.CreatedAt descending, task.Id
               select new OpenTaskRow { TaskId = task.TaskId, OrderId = order.OrderId };
    }

    /// <summary>
    /// Aktive Lagerkunden der Auftragsgruppe ohne Unterscheidung von Gross- und Kleinschreibung (<c>ILIKE</c> ohne
    /// Platzhalter; Index <c>wms_clients (tenant_id, …)</c>, die Tabelle hat wenige Zeilen).
    /// </summary>
    internal static IQueryable<WmsClientId> ClientsByOrderGroupQuery(IQueryable<WmsClient> clients, string orderGroup)
    {
        var pattern = EscapeLike(orderGroup.Trim());
        return clients.AsNoTracking()
            .Where(client => client.IsActive && EF.Functions.ILike(client.OrderGroup, pattern, LikeEscape))
            .OrderBy(client => client.Number)
            .ThenBy(client => client.Id)
            .Select(client => client.Id);
    }

    /// <summary>
    /// Nicht gelöschte Dokumente des Auftrags mit Inhaltsart und Grösse der Datei, ohne <c>content</c> (Index
    /// <c>wms_task_documents (tenant_id, order_id)</c>, Primärschlüssel von <c>wms_files</c>), älteste zuerst.
    /// </summary>
    internal static IQueryable<DocumentRow> DocumentsQuery(IQueryable<WmsTaskDocument> documents, IQueryable<WmsFile> files, Guid orderId) =>
        from document in documents.AsNoTracking()
        join file in files.AsNoTracking() on document.FileId equals file.Id into found
        from file in found.DefaultIfEmpty()
        where document.OrderId == orderId && !document.IsDeleted
        orderby document.CreatedAt, document.Id
        select new DocumentRow
        {
            Id = document.Id,
            OrderId = document.OrderId,
            TaskId = document.TaskId,
            Kind = document.Kind,
            FileName = document.FileName,
            ContentType = file == null ? null : file.ContentType,
            SizeBytes = file == null ? null : file.SizeBytes,
            CreatedAt = document.CreatedAt,
        };

    /// <summary>Text als <c>LIKE</c>-Muster ohne Platzhalter.</summary>
    internal static string EscapeLike(string value) =>
        value.Replace(LikeEscape, LikeEscape + LikeEscape, StringComparison.Ordinal)
            .Replace("%", LikeEscape + "%", StringComparison.Ordinal)
            .Replace("_", LikeEscape + "_", StringComparison.Ordinal);

    /// <summary>Vom Benutzer gesperrte Etappen nicht gelöschter Aufträge (Index <c>wms_tasks.locked_by_user_id</c>).</summary>
    internal static IQueryable<Guid> LockedTaskIdsQuery(IQueryable<WmsTask> tasks, IQueryable<WmsOrder> orders, Guid userId) =>
        from task in tasks.AsNoTracking()
        join order in orders.AsNoTracking() on task.WmsOrderId equals order.Id
        where task.LockedByUserId == userId
        orderby task.LockedAt, task.Id
        select task.TaskId;

    /// <summary>Aufträge des Lagerkunden, jüngste zuerst (Index <c>wms_orders (tenant_id, client_id)</c>).</summary>
    internal static IQueryable<Guid> OrderIdsQuery(IQueryable<WmsOrder> orders, Guid clientId)
    {
        var client = WmsClientId.From(clientId);
        return orders.AsNoTracking()
            .Where(order => order.ClientId == client)
            .OrderByDescending(order => order.CreatedAt)
            .ThenBy(order => order.Id)
            .Select(order => order.OrderId);
    }

    /// <summary>Bestand der Artikel mit Menge &gt; 0, grösste zuerst (Index <c>stock_balances (tenant_id, item_id)</c>).</summary>
    internal static IQueryable<StockBalance> StockQuery(IQueryable<StockBalance> balances, Guid[] itemIds) =>
        balances.AsNoTracking()
            .Where(balance => itemIds.Contains(balance.ItemId) && balance.Quantity > 0m)
            .OrderByDescending(balance => balance.Quantity)
            .ThenBy(balance => balance.Id);

    /// <summary>Zeile von <see cref="OpenTasksQuery"/>.</summary>
    internal sealed class OpenTaskRow
    {
        public Guid TaskId { get; init; }

        public Guid OrderId { get; init; }
    }

    /// <summary>Zeile von <see cref="DocumentsQuery"/>.</summary>
    internal sealed class DocumentRow
    {
        public Guid Id { get; init; }

        public Guid OrderId { get; init; }

        public Guid TaskId { get; init; }

        public WmsTaskDocumentKind Kind { get; init; }

        public string FileName { get; init; } = string.Empty;

        public string? ContentType { get; init; }

        public long? SizeBytes { get; init; }

        public DateTimeOffset CreatedAt { get; init; }
    }

    /// <summary>Zeile von <see cref="TaskPartsQuery"/>.</summary>
    internal sealed class TaskPartRow
    {
        public Guid TaskId { get; init; }

        public Guid OrderId { get; init; }

        public WmsOrderId WmsOrderId { get; init; }

        public WmsClientId ClientId { get; init; }

        public string ClientName { get; init; } = string.Empty;

        public WmsClientBranchId? ClientBranchId { get; init; }

        public Guid? LockedByUserId { get; init; }

        public WmsDirection? LockedDirection { get; init; }

        public DateTimeOffset? LockedAt { get; init; }

        public DateTimeOffset? ClosedAt { get; init; }
    }

    /// <summary>Zeile von <see cref="OrderPartQuery"/>.</summary>
    internal sealed class OrderPartRow
    {
        public WmsOrderId Id { get; init; }

        public Guid OrderId { get; init; }

        public WmsClientId ClientId { get; init; }

        public string ClientName { get; init; } = string.Empty;

        public WmsClientBranchId? ClientBranchId { get; init; }

        public WmsOrderSource Source { get; init; }

        public Guid? RequestId { get; init; }

        public Guid? PortalAccountId { get; init; }

        public int? LegacyOrderUserId { get; init; }
    }

    /// <summary>Zeile von <see cref="LinesQuery"/>.</summary>
    internal sealed class LineRowData
    {
        public WmsOrderLineId LineId { get; init; }

        public Guid TaskId { get; init; }

        public int Sequence { get; init; }

        public WmsItemId ItemId { get; init; }

        public string? ItemNumber { get; init; }

        public string? ItemName { get; init; }

        public bool? HasSerialNumbers { get; init; }

        public bool? HasAssetNumber { get; init; }

        public int LineTypeNumber { get; init; }

        public decimal Quantity { get; init; }

        public decimal DeliveredQuantity { get; init; }

        public decimal UnitPrice { get; init; }

        public decimal? Duration { get; init; }

        public string Room { get; init; } = string.Empty;

        public WmsProcessingState State { get; init; }

        public bool IsAdditional { get; init; }
    }
}
