using System.Linq.Expressions;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Bookings;

/// <summary>
/// Warteschlange des Abgleichs über <c>warehouse.stock_movements</c>. Alle Abfragen lesen nur offene
/// Nachmeldungen (<c>order_sync = 1</c>) über den Teilindex <c>(order_sync, sync_attempts, booked_at)</c>; der
/// Mandant kommt aus dem Filter des Modells. Die Liste ist auf 500 Zeilen begrenzt, die Zählung auf die wenigen
/// Stände des Versuchszählers, die Gründe auf <see cref="BookingLimits.MaxSyncReasons"/> Zeilen (nur Bewegungen mit
/// mindestens einem Fehlschlag).
/// </summary>
internal sealed class StockSyncQueue(WarehouseDbContext context) : IStockSyncQueue
{
    /// <summary>Höchstens so viele offene Nachmeldungen je Aufruf.</summary>
    public const int MaxTake = 500;

    /// <inheritdoc />
    public async Task<IReadOnlyList<StockMovement>> ListDueAsync(int take, DateTimeOffset now, bool includeWaiting, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(take, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(take, MaxTake);
        return await DueQuery(context.Set<StockMovement>(), take, now, includeWaiting).ToListAsync(ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<SyncBacklog> CountAsync(CancellationToken ct = default)
    {
        var rows = await CountQuery(context.Set<StockMovement>().AsNoTracking()).ToListAsync(ct).ConfigureAwait(false);
        var open = rows.Sum(row => row.Value);
        var stalled = rows.Where(row => StockSyncRules.IsStalled(row.Key)).Sum(row => row.Value);
        var retrying = rows.Where(row => row.Key > 0 && !StockSyncRules.IsStalled(row.Key)).Sum(row => row.Value);
        return new SyncBacklog(open, retrying, stalled);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SyncBacklogReason>> ListReasonsAsync(CancellationToken ct = default)
    {
        var rows = await ReasonQuery(context.Set<StockMovement>().AsNoTracking()).ToListAsync(ct).ConfigureAwait(false);
        return rows.Select(row => new SyncBacklogReason(row.Reason, row.Count, row.Stalled)).ToList();
    }

    /// <inheritdoc />
    public Task SaveAsync(CancellationToken ct = default) => context.SaveChangesAsync(ct);

    /// <summary>
    /// Die fälligen offenen Bewegungen: die wenigsten Versuche zuerst, darin die ältesten; die Zeilen einer Buchung
    /// bleiben beisammen. Von Hand (<paramref name="includeWaiting"/>) auch die wartenden und stehen gebliebenen.
    /// </summary>
    internal static IQueryable<StockMovement> DueQuery(IQueryable<StockMovement> movements, int take, DateTimeOffset now, bool includeWaiting)
    {
        var query = movements.Where(movement => movement.OrderSync == SyncState.Pending);
        if (!includeWaiting)
        {
            query = query.Where(DueCondition(now));
        }

        return query
            .OrderBy(movement => movement.SyncAttempts)
            .ThenBy(movement => movement.BookedAt)
            .ThenBy(movement => movement.BookingId)
            .ThenBy(movement => movement.LineNumber)
            .Take(take);
    }

    /// <summary>
    /// <see cref="StockSyncRules.IsDue"/> als Bedingung der Abfrage: kein Fehlschlag, ODER je Zahl der Fehlschläge
    /// unter <see cref="StockSyncRules.MaxAttempts"/> der letzte Versuch nicht nach dem Zeitpunkt, ab dem sie fällig
    /// ist. Die Zeitpunkte sind Parameter.
    /// </summary>
    internal static Expression<Func<StockMovement, bool>> DueCondition(DateTimeOffset now)
    {
        Expression<Func<StockMovement, bool>> condition = movement => movement.SyncAttempts <= 0;
        for (var attempts = 1; attempts < StockSyncRules.MaxAttempts; attempts++)
        {
            var level = attempts;
            var dueBefore = StockSyncRules.DueBefore(level, now).ToUniversalTime();
            Expression<Func<StockMovement, bool>> due = movement =>
                movement.SyncAttempts == level
                && (movement.LastSyncAttemptAt == null || movement.LastSyncAttemptAt <= dueBefore);
            condition = StockJournalReader.Either(condition, due);
        }

        return condition;
    }

    /// <summary>Anzahl offener Nachmeldungen je Zahl der Fehlschläge (höchstens <see cref="StockSyncRules.MaxAttempts"/> + 1 Zeilen).</summary>
    internal static IQueryable<KeyValuePair<int, int>> CountQuery(IQueryable<StockMovement> movements) =>
        movements
            .Where(movement => movement.OrderSync == SyncState.Pending)
            .GroupBy(movement => movement.SyncAttempts)
            .Select(group => new { Attempts = group.Key, Count = group.Count() })
            .OrderBy(row => row.Attempts)
            .Take(StockSyncRules.MaxAttempts + 2)
            .Select(row => new KeyValuePair<int, int>(row.Attempts, row.Count));

    /// <summary>
    /// Offene Nachmeldungen mit mindestens einem Fehlschlag je Grund (<c>sync_note</c>), die häufigsten zuerst,
    /// höchstens <see cref="BookingLimits.MaxSyncReasons"/> Zeilen.
    /// </summary>
    internal static IQueryable<ReasonRow> ReasonQuery(IQueryable<StockMovement> movements) =>
        movements
            .Where(movement => movement.OrderSync == SyncState.Pending && movement.SyncAttempts > 0)
            .GroupBy(movement => movement.SyncNote)
            .Select(group => new ReasonRow
            {
                Reason = group.Key,
                Count = group.Count(),
                Stalled = group.Count(movement => movement.SyncAttempts >= StockSyncRules.MaxAttempts),
            })
            .OrderByDescending(row => row.Count)
            .ThenBy(row => row.Reason)
            .Take(BookingLimits.MaxSyncReasons);

    /// <summary>Zeile der Zählung je Grund.</summary>
    internal sealed class ReasonRow
    {
        public string Reason { get; init; } = string.Empty;

        public int Count { get; init; }

        public int Stalled { get; init; }
    }
}
