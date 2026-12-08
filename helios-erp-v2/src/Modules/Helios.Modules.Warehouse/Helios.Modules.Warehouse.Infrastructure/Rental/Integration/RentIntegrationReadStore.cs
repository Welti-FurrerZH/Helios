using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Integration;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Rental.Integration;

/// <summary>
/// Umsetzung von <see cref="IRentIntegrationReadStore"/> über <see cref="WarehouseDbContext"/>: ohne Verfolgung,
/// mit den Filtern des Modells (Mandant, nicht gelöscht).
/// </summary>
/// <remarks>
/// Jede Abfrage ist auf Aufträge, Artikel, Bewegungen oder eine Obergrenze beschränkt und läuft über einen Index
/// aus Entwurf «Mietkonto» 3.6: <c>rent_account_lines</c> (tenant, order_id), (tenant, task_id, item_id),
/// (tenant, item_id), (tenant, account_id) gefiltert <c>quantity &lt;&gt; returned_quantity</c>;
/// <c>rent_journal_entries</c> (line_id, value_date), (tenant, movement_id) gefiltert
/// <c>movement_id is not null</c>, (tenant) gefiltert <c>is_recorded_in_history = false and kind in (3, 4)</c>.
/// Die Bedingung <c>Quantity != ReturnedQuantity</c> steht wörtlich in den Abfragen der offenen Positionen, damit
/// PostgreSQL den gefilterten Index nehmen kann.
/// </remarks>
internal sealed class RentIntegrationReadStore(WarehouseDbContext context) : IRentIntegrationReadStore
{
    /// <summary>Obergrenze der Zeilen einer Abfrage je Auftrag oder Block (Schutz; heute 75'000 Positionen insgesamt).</summary>
    public const int RowLimit = 100_000;

    private IQueryable<RentAccountLine> Lines => context.Set<RentAccountLine>().AsNoTracking();

    private IQueryable<RentJournalEntry> Entries => context.Set<RentJournalEntry>().AsNoTracking();

    private IQueryable<RentAccount> Accounts => context.Set<RentAccount>().AsNoTracking();

    public async Task<IReadOnlyList<OpenRentQuantity>> ListOpenRentQuantitiesAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var rows = await OpenRentQuantitiesQuery(orderId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(row => new OpenRentQuantity(row.OrderId, row.TaskId, row.PositionId, row.ItemId, row.Id.Value, row.Quantity - row.ReturnedQuantity))
            .ToList();
    }

    public async Task<IReadOnlyList<RentMovementLineRow>> ListLinesWithMovementsAsync(IReadOnlyCollection<Guid> movementIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(movementIds);
        var result = new List<RentMovementLineRow>();
        foreach (var chunk in Chunks(movementIds))
        {
            var rows = await MovementLinesQuery(chunk).ToListAsync(cancellationToken).ConfigureAwait(false);
            result.AddRange(rows.Where(row => row.MovementId is not null).Select(row => new RentMovementLineRow(row.MovementId!.Value, row.LineId.Value)));
        }

        return result;
    }

    public async Task<Guid?> FindOpenDeliveryLineIdAsync(Guid accountId, Guid itemId, Guid taskId, CancellationToken cancellationToken)
    {
        var id = await OpenDeliveryLineQuery(RentAccountId.From(accountId), itemId, taskId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        return id.IsEmpty ? null : id.Value;
    }

    public async Task<IReadOnlyList<RentPeriodSourceRow>> ListPeriodSourcesAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(orderIds);
        var lines = new List<PeriodLine>();
        foreach (var chunk in Chunks(orderIds))
        {
            lines.AddRange(await PeriodLinesQuery(chunk).ToListAsync(cancellationToken).ConfigureAwait(false));
        }

        var movements = new Dictionary<RentAccountLineId, List<RentJournalMovementRow>>();
        foreach (var chunk in lines.Select(line => line.Id).Distinct().Chunk(RentIntegrationSupport.MaxIds))
        {
            var rows = await PeriodMovementsQuery(chunk).ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var row in rows)
            {
                if (!movements.TryGetValue(row.LineId, out var list))
                {
                    list = [];
                    movements[row.LineId] = list;
                }

                list.Add(new RentJournalMovementRow(row.ValueDate, row.MoveType, row.Quantity));
            }
        }

        return lines
            .Select(line => new RentPeriodSourceRow(
                line.Id.Value,
                line.OrderId,
                line.TaskId,
                line.ItemId,
                line.OrderNumber,
                line.TaskNumber,
                line.IsWarehouseRent,
                line.EnteredAt,
                line.LegacyBilledThrough,
                line.LastInvoicedThrough,
                movements.TryGetValue(line.Id, out var list) ? list : [],
                line.FixedPricePerPeriod))
            .ToList();
    }

    public async Task<int> CountOpenRentItemsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(orderIds);
        var count = 0;
        foreach (var chunk in Chunks(orderIds))
        {
            count += await OpenRentItemsQuery(chunk).CountAsync(cancellationToken).ConfigureAwait(false);
        }

        return count;
    }

    public Task<bool> HasOpenGoodsAsync(Guid orderId, CancellationToken cancellationToken) =>
        OpenGoodsQuery(orderId).AnyAsync(cancellationToken);

    public async Task<IReadOnlyList<RentItemQuantityRow>> SumBalancesByItemAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        var result = new List<RentItemQuantityRow>();
        foreach (var chunk in Chunks(itemIds))
        {
            var rows = await BalancesByItemQuery(chunk).ToListAsync(cancellationToken).ConfigureAwait(false);
            result.AddRange(rows.Select(row => new RentItemQuantityRow(row.ItemId, row.Quantity)));
        }

        return result;
    }

    public async Task<IReadOnlyList<Guid>> ListAutoCloseCandidateIdsAsync(int limit, CancellationToken cancellationToken)
    {
        var ids = await AutoCloseCandidatesQuery(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
        return ids.Select(id => id.Value).ToList();
    }

    public async Task<IReadOnlyList<RentHistoryLineRow>> ListHistoryBalanceLinesAsync(int limit, CancellationToken cancellationToken)
    {
        var rows = await HistoryBalanceQuery(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(row => row.ToRow()).ToList();
    }

    public async Task<IReadOnlyList<RentHistorySaleRow>> ListHistorySalesAsync(int limit, CancellationToken cancellationToken)
    {
        var rows = await HistorySalesQuery(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(row => new RentHistorySaleRow(row.EntryId.Value, row.Line.ToRow(), row.Quantity, row.ValueDate, row.PositionId)).ToList();
    }

    /// <summary>R-03, LE R-L31: nicht geschlossen, Saldo &gt; 0, Konto der Art «Miete», nach Eingang.</summary>
    internal IQueryable<OpenLine> OpenRentQuantitiesQuery(Guid orderId) =>
        (from line in Lines
         where line.OrderId == orderId
               && !line.IsClosed
               && line.Quantity != line.ReturnedQuantity
               && line.Quantity > line.ReturnedQuantity
         join account in Accounts on line.AccountId equals account.Id
         where account.Kind == RentAccountKind.Rent
         orderby line.EnteredAt, line.Id
         select new OpenLine(line.Id, line.OrderId, line.TaskId, line.PositionId, line.ItemId, line.Quantity, line.ReturnedQuantity))
        .Take(RowLimit);

    /// <summary>R-04: Journalzeilen dieser Lagerbewegungen, über (tenant, movement_id).</summary>
    internal IQueryable<MovementLine> MovementLinesQuery(IReadOnlyCollection<Guid> movementIds)
    {
        var wanted = movementIds.Select(id => (Guid?)id).ToList();
        return Entries
            .Where(entry => entry.MovementId != null && wanted.Contains(entry.MovementId))
            .Select(entry => new MovementLine(entry.MovementId, entry.LineId))
            .Take(RowLimit);
    }

    /// <summary>R-02: jüngste nicht geschlossene Position zu Konto, Artikel und Etappe, über (tenant, task_id, item_id).</summary>
    internal IQueryable<RentAccountLineId> OpenDeliveryLineQuery(RentAccountId accountId, Guid itemId, Guid taskId) =>
        Lines
            .Where(line => line.TaskId == taskId && line.ItemId == itemId && line.AccountId == accountId && !line.IsClosed)
            .OrderByDescending(line => line.EnteredAt)
            .ThenByDescending(line => line.Id)
            .Select(line => line.Id);

    /// <summary>R-30: alle nicht geschlossenen Positionen beider Kontoarten dieser Aufträge, über (tenant, order_id).</summary>
    internal IQueryable<PeriodLine> PeriodLinesQuery(IReadOnlyCollection<Guid> orderIds)
    {
        var wanted = orderIds.ToList();
        return Lines
            .Where(line => wanted.Contains(line.OrderId) && !line.IsClosed)
            .Select(line => new PeriodLine(
                line.Id,
                line.OrderId,
                line.TaskId,
                line.ItemId,
                line.OrderNumber,
                line.TaskNumber,
                line.IsWarehouseRent,
                line.EnteredAt,
                line.LegacyBilledThrough,
                line.LastInvoicedThrough,
                line.FixedPricePerPeriod))
            .Take(RowLimit);
    }

    /// <summary>Journal der Positionen für die Periodenrechnung, über (line_id, value_date).</summary>
    internal IQueryable<PeriodMovement> PeriodMovementsQuery(IReadOnlyCollection<RentAccountLineId> lineIds)
    {
        var wanted = lineIds.ToList();
        return Entries
            .Where(entry => wanted.Contains(entry.LineId))
            .OrderBy(entry => entry.LineId)
            .ThenBy(entry => entry.ValueDate)
            .ThenBy(entry => entry.MovedAt)
            .Select(entry => new PeriodMovement(entry.LineId, entry.ValueDate, entry.MoveType, entry.Quantity))
            .Take(RowLimit);
    }

    /// <summary>R-43: nicht geschlossen, Menge &gt; Rücknahme, ohne Lagermiete, über (tenant, order_id).</summary>
    internal IQueryable<RentAccountLine> OpenRentItemsQuery(IReadOnlyCollection<Guid> orderIds)
    {
        var wanted = orderIds.ToList();
        return Lines.Where(line => wanted.Contains(line.OrderId)
                                   && !line.IsClosed
                                   && line.Quantity != line.ReturnedQuantity
                                   && line.Quantity > line.ReturnedQuantity
                                   && !line.IsWarehouseRent);
    }

    /// <summary>R-44: nicht geschlossen, Menge ≠ Rücknahme, beide Kontoarten, über (tenant, order_id).</summary>
    internal IQueryable<RentAccountLine> OpenGoodsQuery(Guid orderId) =>
        Lines.Where(line => line.OrderId == orderId && !line.IsClosed && line.Quantity != line.ReturnedQuantity);

    /// <summary>R-06: Summe der Salden je Artikel, über (tenant, item_id).</summary>
    internal IQueryable<ItemBalance> BalancesByItemQuery(IReadOnlyCollection<Guid> itemIds)
    {
        var wanted = itemIds.ToList();
        return Lines
            .Where(line => wanted.Contains(line.ItemId))
            .GroupBy(line => line.ItemId)
            .Select(group => new ItemBalance(group.Key, group.Sum(line => line.Quantity - line.ReturnedQuantity)));
    }

    /// <summary>R-46: über den gefilterten Index (tenant, account_id) where quantity &lt;&gt; returned_quantity.</summary>
    internal IQueryable<RentAccountLineId> AutoCloseCandidatesQuery(int limit) =>
        Lines
            .Where(line => line.Quantity != line.ReturnedQuantity
                           && line.Quantity > line.ReturnedQuantity
                           && line.PositionId != null
                           && line.ItemGroupTypeNumber == RentLineRules.RentGroupType
                           && !line.IsWarehouseRent
                           && !line.HasSerialNumbers)
            .OrderBy(line => line.Id)
            .Select(line => line.Id)
            .Take(Math.Clamp(limit, 0, RowLimit));

    /// <summary>R-51: über den gefilterten Index (tenant, account_id) where quantity &lt;&gt; returned_quantity.</summary>
    internal IQueryable<HistoryLine> HistoryBalanceQuery(int limit) =>
        (from line in Lines
         where !line.IsClosed
               && line.Quantity != line.ReturnedQuantity
               && line.Quantity > line.ReturnedQuantity
               && line.PositionId != null
               && line.ItemGroupTypeNumber == RentLineRules.RentGroupType
               && !line.IsWarehouseRent
         join account in Accounts on line.AccountId equals account.Id
         orderby line.Id
         select new HistoryLine(
             line.Id,
             account.CustomerId,
             line.OrderId,
             line.TaskId,
             line.PositionId,
             line.ItemId,
             line.Quantity,
             line.ReturnedQuantity,
             line.DossierNumber,
             line.OrderNumber,
             line.DepartmentId,
             line.BranchId))
        .Take(Math.Clamp(limit, 0, RowLimit));

    /// <summary>R-52: über den gefilterten Index (tenant) where is_recorded_in_history = false and kind in (3, 4).</summary>
    internal IQueryable<HistorySale> HistorySalesQuery(int limit) =>
        (from entry in Entries
         where !entry.IsRecordedInHistory && (entry.Kind == RentEntryKind.Sale || entry.Kind == RentEntryKind.AutoReturn)
         join line in Lines on entry.LineId equals line.Id
         where line.IsClosed
               && line.Quantity == line.ReturnedQuantity
               && line.ItemGroupTypeNumber == RentLineRules.RentGroupType
               && !line.IsWarehouseRent
         join account in Accounts on line.AccountId equals account.Id
         orderby entry.Id
         select new HistorySale(
             entry.Id,
             new HistoryLine(
                 line.Id,
                 account.CustomerId,
                 line.OrderId,
                 line.TaskId,
                 line.PositionId,
                 line.ItemId,
                 line.Quantity,
                 line.ReturnedQuantity,
                 line.DossierNumber,
                 line.OrderNumber,
                 line.DepartmentId,
                 line.BranchId),
             entry.Quantity,
             entry.ValueDate,
             entry.PositionId))
        .Take(Math.Clamp(limit, 0, RowLimit));

    private static IEnumerable<Guid[]> Chunks(IEnumerable<Guid> ids) =>
        ids.Where(id => id != Guid.Empty).Distinct().Chunk(RentIntegrationSupport.MaxIds);

    internal sealed record OpenLine(RentAccountLineId Id, Guid OrderId, Guid TaskId, Guid? PositionId, Guid ItemId, decimal Quantity, decimal ReturnedQuantity);

    internal sealed record MovementLine(Guid? MovementId, RentAccountLineId LineId);

    internal sealed record PeriodLine(
        RentAccountLineId Id,
        Guid OrderId,
        Guid TaskId,
        Guid ItemId,
        int OrderNumber,
        int TaskNumber,
        bool IsWarehouseRent,
        DateTimeOffset EnteredAt,
        DateOnly? LegacyBilledThrough,
        DateOnly? LastInvoicedThrough,
        decimal? FixedPricePerPeriod);

    internal sealed record PeriodMovement(RentAccountLineId LineId, DateOnly ValueDate, RentMoveType MoveType, decimal Quantity);

    internal sealed record ItemBalance(Guid ItemId, decimal Quantity);

    internal sealed record HistoryLine(
        RentAccountLineId Id,
        Guid CustomerId,
        Guid OrderId,
        Guid TaskId,
        Guid? PositionId,
        Guid ItemId,
        decimal Quantity,
        decimal ReturnedQuantity,
        long? DossierNumber,
        int OrderNumber,
        Guid DepartmentId,
        Guid? BranchId)
    {
        public RentHistoryLineRow ToRow() =>
            new(Id.Value, CustomerId, OrderId, TaskId, PositionId, ItemId, Quantity, ReturnedQuantity, DossierNumber, OrderNumber, DepartmentId, BranchId);
    }

    internal sealed record HistorySale(RentJournalEntryId EntryId, HistoryLine Line, decimal Quantity, DateOnly ValueDate, Guid? PositionId);
}
