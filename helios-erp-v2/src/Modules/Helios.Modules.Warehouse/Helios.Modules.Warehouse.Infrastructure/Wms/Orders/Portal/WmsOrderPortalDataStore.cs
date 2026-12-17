using System.Globalization;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Orders.Portal;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Orders.Portal;

/// <summary>
/// Ablage und Leser der Portaldaten (<c>wms_order_portal_data</c>, Paket WAP). Alle Abfragen laufen über Mandant und
/// Lagerkunde bzw. Auftrag und sind begrenzt; Textfilter enthalten (ILIKE) innerhalb des Lagerkunden.
/// </summary>
internal sealed class WmsOrderPortalDataStore(WarehouseDbContext context) : IWmsOrderPortalDataStore
{
    /// <inheritdoc />
    public Task<WmsOrderPortalData?> GetByOrderAsync(Guid orderId, CancellationToken cancellationToken) =>
        context.Set<WmsOrderPortalData>().FirstOrDefaultAsync(data => data.OrderId == orderId, cancellationToken);

    /// <inheritdoc />
    public void Add(WmsOrderPortalData data) => context.Set<WmsOrderPortalData>().Add(data);

    /// <inheritdoc />
    public void Remove(WmsOrderPortalData data) => context.Set<WmsOrderPortalData>().Remove(data);

    /// <inheritdoc />
    public async Task<WmsOrderPortalEntry?> FindAsync(Guid clientId, Guid orderId, CancellationToken cancellationToken)
    {
        if (clientId == Guid.Empty || orderId == Guid.Empty)
        {
            return null;
        }

        var row = await EntryQuery(context.Set<WmsOrderPortalData>(), context.Set<WmsOrder>(), WmsClientId.From(clientId), orderId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        return row?.ToEntry();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsOrderPortalEntry>> FindManyAsync(Guid clientId, IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(orderIds);
        var result = new List<WmsOrderPortalEntry>();
        if (clientId == Guid.Empty)
        {
            return result;
        }

        foreach (var chunk in orderIds.Where(id => id != Guid.Empty).Distinct().Chunk(WmsOrderLimits.ReaderChunk))
        {
            var rows = await EntriesQuery(context.Set<WmsOrderPortalData>(), context.Set<WmsOrder>(), WmsClientId.From(clientId), chunk)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            result.AddRange(rows.Select(row => row.ToEntry()));
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsPortalStatusCandidate>> ListStatusCandidatesAsync(
        Guid clientId,
        WmsPortalOrderFilter filter,
        WmsPortalOrderSort sort,
        bool descending,
        int limit,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        if (clientId == Guid.Empty || limit <= 0)
        {
            return [];
        }

        var rows = await CandidatesQuery(
                SearchQuery(context.Set<WmsOrderPortalData>(), context.Set<WmsOrder>(), WmsClientId.From(clientId), filter),
                sort,
                descending,
                Math.Min(limit, WmsPortalOrderLimits.MaxStatusScan))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.Select(row => new WmsPortalStatusCandidate(row.OrderId, row.TaskId, row.RequestedStatus)).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsPortalAttachmentKey>> ListAttachmentKeysAsync(Guid orderId, int limit, CancellationToken cancellationToken)
    {
        if (orderId == Guid.Empty || limit <= 0)
        {
            return [];
        }

        var rows = await AttachmentKeysQuery(context.Set<WmsTaskDocument>(), context.Set<WmsFile>(), orderId)
            .Take(limit)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.Select(row => new WmsPortalAttachmentKey(row.Id, row.FileName, row.Sha256 ?? string.Empty)).ToList();
    }

    /// <inheritdoc />
    public async Task<WmsOrderPortalEntryPage> SearchAsync(
        Guid clientId,
        WmsPortalOrderFilter filter,
        WmsPortalOrderSort sort,
        bool descending,
        int skip,
        int take,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        if (clientId == Guid.Empty || take <= 0)
        {
            return new WmsOrderPortalEntryPage([], 0);
        }

        var query = SearchQuery(context.Set<WmsOrderPortalData>(), context.Set<WmsOrder>(), WmsClientId.From(clientId), filter);
        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        if (total == 0 || skip >= total)
        {
            return new WmsOrderPortalEntryPage([], total);
        }

        var rows = await Sorted(query, sort, descending)
            .Skip(Math.Max(skip, 0))
            .Take(Math.Min(take, WmsPortalOrderLimits.MaxStatusScan))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new WmsOrderPortalEntryPage(rows.Select(row => row.ToEntry()).ToList(), total);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsPortalLineRow>> ListLinesAsync(IReadOnlyCollection<Guid> taskIds, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        var result = new List<WmsPortalLineRow>();
        foreach (var chunk in taskIds.Where(id => id != Guid.Empty).Distinct().Chunk(WmsOrderLimits.ReaderChunk))
        {
            if (result.Count >= limit)
            {
                break;
            }

            var rows = await LinesQuery(context.Set<WmsOrderLine>(), context.Set<WmsItem>(), chunk)
                .Take(limit - result.Count)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            result.AddRange(rows.Select(row => new WmsPortalLineRow(
                row.LineId.Value,
                row.TaskId,
                row.Sequence,
                row.ItemId.Value,
                row.ItemNumber ?? string.Empty,
                row.ItemName ?? string.Empty,
                row.Quantity,
                row.Duration,
                row.LineTypeNumber,
                row.Room,
                row.UnitPrice)));
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsTaskDocumentInfo>> ListAttachmentsAsync(IReadOnlyCollection<Guid> orderIds, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(orderIds);
        var result = new List<WmsTaskDocumentInfo>();
        foreach (var chunk in orderIds.Where(id => id != Guid.Empty).Distinct().Chunk(WmsOrderLimits.ReaderChunk))
        {
            if (result.Count >= limit)
            {
                break;
            }

            var rows = await AttachmentsQuery(context.Set<WmsTaskDocument>(), context.Set<WmsFile>(), chunk)
                .Take(limit - result.Count)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            result.AddRange(rows.Select(row => new WmsTaskDocumentInfo(
                row.Id,
                row.OrderId,
                row.TaskId,
                row.Kind,
                row.FileName,
                row.ContentType ?? string.Empty,
                row.SizeBytes ?? 0L,
                row.CreatedAt)));
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> ListCostCentersAsync(Guid clientId, int limit, CancellationToken cancellationToken) =>
        clientId == Guid.Empty || limit <= 0
            ? []
            : await CostCentersQuery(context.Set<WmsOrderPortalData>(), context.Set<WmsOrder>(), WmsClientId.From(clientId))
                .Take(limit)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

    /// <summary>Ein Auftrag des Lagerkunden (Index <c>(tenant_id, order_id)</c>), nur mit nicht gelöschtem WMS-Teil.</summary>
    internal static IQueryable<EntryRow> EntryQuery(IQueryable<WmsOrderPortalData> data, IQueryable<WmsOrder> orders, WmsClientId clientId, Guid orderId) =>
        from row in data.AsNoTracking()
        join order in orders.AsNoTracking() on row.OrderId equals order.OrderId
        where row.OrderId == orderId && row.ClientId == clientId && order.ClientId == clientId
        select new EntryRow { Data = row, Revision = order.Revision, PortalAccountId = order.PortalAccountId, LegacyOrderUserId = order.LegacyOrderUserId };

    /// <summary>Aufträge des Lagerkunden unter den Ids (Index <c>(tenant_id, order_id)</c>), nur mit nicht gelöschtem WMS-Teil.</summary>
    internal static IQueryable<EntryRow> EntriesQuery(IQueryable<WmsOrderPortalData> data, IQueryable<WmsOrder> orders, WmsClientId clientId, Guid[] orderIds) =>
        from row in data.AsNoTracking()
        join order in orders.AsNoTracking() on row.OrderId equals order.OrderId
        where orderIds.Contains(row.OrderId) && row.ClientId == clientId && order.ClientId == clientId
        select new EntryRow { Data = row, Revision = order.Revision, PortalAccountId = order.PortalAccountId, LegacyOrderUserId = order.LegacyOrderUserId };

    /// <summary>Schmale Zeilen der Suche in ihrer Folge (ohne Adressen und Texte), begrenzt.</summary>
    internal static IQueryable<CandidateRow> CandidatesQuery(IQueryable<EntryRow> query, WmsPortalOrderSort sort, bool descending, int limit) =>
        Sorted(query, sort, descending)
            .Take(limit)
            .Select(row => new CandidateRow { OrderId = row.Data.OrderId, TaskId = row.Data.TaskId, RequestedStatus = row.Data.RequestedStatus });

    /// <summary>
    /// Dateiname und SHA-256 der Anhänge aus dem Portal eines Auftrags (Index <c>wms_task_documents (tenant_id, order_id)</c>,
    /// Inhalt über den Schlüssel von <c>wms_files</c>; der Inhalt selbst wird nicht gelesen).
    /// </summary>
    internal static IQueryable<AttachmentKeyRow> AttachmentKeysQuery(IQueryable<WmsTaskDocument> documents, IQueryable<WmsFile> files, Guid orderId) =>
        from document in documents.AsNoTracking()
        join file in files.AsNoTracking() on document.FileId equals file.Id into found
        from file in found.DefaultIfEmpty()
        where document.OrderId == orderId && document.Kind == WmsTaskDocumentKind.PortalAttachment
        orderby document.CreatedAt, document.Id
        select new AttachmentKeyRow { Id = document.Id, FileName = document.FileName, Sha256 = file == null ? null : file.Sha256 };

    /// <summary>
    /// Aufträge des Lagerkunden nach Filter (Index <c>(tenant_id, client_id, …)</c>): Nummern und Daten gleich, Texte
    /// enthalten, ohne Gross-/Kleinschreibung (wie <c>LIKE '%…%'</c> im Original).
    /// </summary>
    internal static IQueryable<EntryRow> SearchQuery(IQueryable<WmsOrderPortalData> data, IQueryable<WmsOrder> orders, WmsClientId clientId, WmsPortalOrderFilter filter)
    {
        var query = data.AsNoTracking().Where(row => row.ClientId == clientId);
        if (!string.IsNullOrWhiteSpace(filter.OrderNumber))
        {
            query = int.TryParse(filter.OrderNumber.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                ? query.Where(row => row.OrderNumber == number)
                : query.Where(row => row.OrderNumber < 0);
        }

        if (filter.TaskNumber is { } taskNumber)
        {
            query = query.Where(row => row.TaskNumber == taskNumber);
        }

        if (filter.ExecutionDate is { } executionDate)
        {
            query = query.Where(row => row.ExecutionDate == executionDate);
        }

        if (filter.OrderDate is { } orderDate)
        {
            query = query.Where(row => row.OrderDate == orderDate);
        }

        if (Pattern(filter.Title) is { } title)
        {
            query = query.Where(row => EF.Functions.ILike(row.Title, title, WmsOrderReader.LikeEscape));
        }

        if (Pattern(filter.CustomerReference) is { } reference)
        {
            query = query.Where(row => EF.Functions.ILike(row.CustomerReference, reference, WmsOrderReader.LikeEscape));
        }

        if (Pattern(filter.CostCenter) is { } costCenter)
        {
            query = query.Where(row => EF.Functions.ILike(row.CostCenter, costCenter, WmsOrderReader.LikeEscape));
        }

        if (Pattern(filter.ContactPerson) is { } contact)
        {
            query = query.Where(row => EF.Functions.ILike(row.ContactPerson, contact, WmsOrderReader.LikeEscape));
        }

        if (Pattern(filter.ContactEmail) is { } email)
        {
            query = query.Where(row => EF.Functions.ILike(row.ContactEmail, email, WmsOrderReader.LikeEscape));
        }

        if (Pattern(filter.Name1) is { } name1)
        {
            query = query.Where(row => EF.Functions.ILike(row.Names1, name1, WmsOrderReader.LikeEscape));
        }

        if (Pattern(filter.Name2) is { } name2)
        {
            query = query.Where(row => EF.Functions.ILike(row.Names2, name2, WmsOrderReader.LikeEscape));
        }

        return from row in query
               join order in orders.AsNoTracking() on row.OrderId equals order.OrderId
               where order.ClientId == clientId
               select new EntryRow { Data = row, Revision = order.Revision, PortalAccountId = order.PortalAccountId, LegacyOrderUserId = order.LegacyOrderUserId };
    }

    /// <summary>Sortierung nach WR-P39 (Titel, Ausführungsdatum, Auftrags-Nr.), dann fest nach Nummer und Id.</summary>
    internal static IQueryable<EntryRow> Sorted(IQueryable<EntryRow> query, WmsPortalOrderSort sort, bool descending) =>
        (sort, descending) switch
        {
            (WmsPortalOrderSort.ExecutionDate, false) => query.OrderBy(row => row.Data.ExecutionDate).ThenBy(row => row.Data.OrderNumber).ThenBy(row => row.Data.Id),
            (WmsPortalOrderSort.ExecutionDate, true) => query.OrderByDescending(row => row.Data.ExecutionDate).ThenByDescending(row => row.Data.OrderNumber).ThenBy(row => row.Data.Id),
            (WmsPortalOrderSort.OrderNumber, false) => query.OrderBy(row => row.Data.OrderNumber).ThenBy(row => row.Data.TaskNumber).ThenBy(row => row.Data.Id),
            (WmsPortalOrderSort.OrderNumber, true) => query.OrderByDescending(row => row.Data.OrderNumber).ThenByDescending(row => row.Data.TaskNumber).ThenBy(row => row.Data.Id),
            (_, true) => query.OrderByDescending(row => row.Data.Title).ThenByDescending(row => row.Data.OrderNumber).ThenBy(row => row.Data.Id),
            _ => query.OrderBy(row => row.Data.Title).ThenBy(row => row.Data.OrderNumber).ThenBy(row => row.Data.Id),
        };

    /// <summary>Zeilen der Etappen (Index <c>wms_order_lines (task_id, sequence)</c>).</summary>
    internal static IQueryable<LineRow> LinesQuery(IQueryable<WmsOrderLine> lines, IQueryable<WmsItem> items, Guid[] taskIds) =>
        from line in lines.AsNoTracking()
        join item in items.AsNoTracking() on line.ItemId equals item.Id into found
        from item in found.DefaultIfEmpty()
        where taskIds.Contains(line.TaskId)
        orderby line.TaskId, line.Sequence, line.Id
        select new LineRow
        {
            LineId = line.Id,
            TaskId = line.TaskId,
            Sequence = line.Sequence,
            ItemId = line.ItemId,
            ItemNumber = item == null ? null : item.Number,
            ItemName = item == null ? null : item.Name,
            Quantity = line.Quantity,
            Duration = line.Duration,
            LineTypeNumber = line.LineTypeNumber,
            Room = line.Room,
            UnitPrice = line.UnitPrice,
        };

    /// <summary>Anhänge aus dem Portal (Art 2) der Aufträge (Index <c>wms_task_documents (tenant_id, order_id)</c>).</summary>
    internal static IQueryable<AttachmentRow> AttachmentsQuery(IQueryable<WmsTaskDocument> documents, IQueryable<WmsFile> files, Guid[] orderIds) =>
        from document in documents.AsNoTracking()
        join file in files.AsNoTracking() on document.FileId equals file.Id into found
        from file in found.DefaultIfEmpty()
        where orderIds.Contains(document.OrderId) && document.Kind == WmsTaskDocumentKind.PortalAttachment
        orderby document.OrderId, document.CreatedAt, document.Id
        select new AttachmentRow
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

    /// <summary>Nicht leere Kostenstellen der Aufträge des Lagerkunden, ohne Doppel, sortiert (Index <c>(tenant_id, client_id, cost_center)</c>).</summary>
    internal static IQueryable<string> CostCentersQuery(IQueryable<WmsOrderPortalData> data, IQueryable<WmsOrder> orders, WmsClientId clientId) =>
        (from row in data.AsNoTracking()
         join order in orders.AsNoTracking() on row.OrderId equals order.OrderId
         where row.ClientId == clientId && order.ClientId == clientId && row.CostCenter != string.Empty
         select row.CostCenter)
        .Distinct()
        .OrderBy(costCenter => costCenter);

    /// <summary>Muster «enthält» ohne Platzhalter der Eingabe; leer = kein Filter.</summary>
    internal static string? Pattern(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : "%" + WmsOrderReader.EscapeLike(text.Trim()) + "%";

    /// <summary>Zeile von <see cref="EntryQuery"/> und <see cref="SearchQuery"/>.</summary>
    internal sealed class EntryRow
    {
        public WmsOrderPortalData Data { get; init; } = null!;

        public int Revision { get; init; }

        public Guid? PortalAccountId { get; init; }

        public int? LegacyOrderUserId { get; init; }

        public WmsOrderPortalEntry ToEntry() => new(Data, unchecked((uint)Revision), PortalAccountId, LegacyOrderUserId);
    }

    /// <summary>Zeile von <see cref="CandidatesQuery"/>.</summary>
    internal sealed class CandidateRow
    {
        public Guid OrderId { get; init; }

        public Guid TaskId { get; init; }

        public int RequestedStatus { get; init; }
    }

    /// <summary>Zeile von <see cref="AttachmentKeysQuery"/>.</summary>
    internal sealed class AttachmentKeyRow
    {
        public Guid Id { get; init; }

        public string FileName { get; init; } = string.Empty;

        public string? Sha256 { get; init; }
    }

    /// <summary>Zeile von <see cref="LinesQuery"/>.</summary>
    internal sealed class LineRow
    {
        public WmsOrderLineId LineId { get; init; }

        public Guid TaskId { get; init; }

        public int Sequence { get; init; }

        public WmsItemId ItemId { get; init; }

        public string? ItemNumber { get; init; }

        public string? ItemName { get; init; }

        public decimal Quantity { get; init; }

        public decimal? Duration { get; init; }

        public int LineTypeNumber { get; init; }

        public string Room { get; init; } = string.Empty;

        public decimal UnitPrice { get; init; }
    }

    /// <summary>Zeile von <see cref="AttachmentsQuery"/>.</summary>
    internal sealed class AttachmentRow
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
}
