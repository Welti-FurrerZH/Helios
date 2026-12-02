using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;

/// <summary>Leser des Journals (nur lesen, geblättert, jede Abfrage begrenzt und über einen Index).</summary>
internal sealed class StockJournalReader(WarehouseDbContext context, WarehouseSettings settings) : IStockJournalReader
{
    /// <summary>Höchstens so viele Zeilen je Seite.</summary>
    public const int MaxPageSize = 5_000;

    /// <summary>Höchstens so viele Bewegungen nach einem Stichtag.</summary>
    public const int MaxDeltaRows = 200_000;

    /// <summary>Höchstens so viele Artikel in der Summe des Journals.</summary>
    public const int MaxTotalsItems = 50_000;

    private IQueryable<StockMovement> Movements => context.Set<StockMovement>().AsNoTracking();

    public async Task<(IReadOnlyList<StockMovement> Items, int Total)> SearchAsync(StockMovementFilter filter, int skip, int take, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentOutOfRangeException.ThrowIfNegative(skip);
        ArgumentOutOfRangeException.ThrowIfLessThan(take, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(take, MaxPageSize);
        EnsureBounded(filter, settings.MaxListRangeDays);

        var query = ApplyFilter(Movements, filter);
        var total = await query.CountAsync(ct).ConfigureAwait(false);
        var items = await Page(query, skip, take).ToListAsync(ct).ConfigureAwait(false);
        return (items, total);
    }

    public async Task<IReadOnlyList<MovementDelta>> ListAfterAsync(DateOnly valueDate, IReadOnlyCollection<Guid>? itemIds, CancellationToken ct = default)
    {
        var result = new List<MovementDelta>();
        if (itemIds is null)
        {
            result.AddRange(await DeltaQuery(Movements, valueDate, null).ToListAsync(ct).ConfigureAwait(false));
            EnsureDeltaLimit(result.Count);
            return result;
        }

        foreach (var chunk in StockModelBuilding.InChunks(itemIds))
        {
            result.AddRange(await DeltaQuery(Movements, valueDate, chunk).ToListAsync(ct).ConfigureAwait(false));
            EnsureDeltaLimit(result.Count);
        }

        return result;
    }

    public async Task<IReadOnlyDictionary<Guid, decimal>> JournalTotalsAsync(IReadOnlyCollection<Guid>? itemIds, CancellationToken ct = default)
    {
        var result = new Dictionary<Guid, decimal>();
        if (itemIds is null)
        {
            var rows = await TotalsQuery(Movements, null).ToListAsync(ct).ConfigureAwait(false);
            if (rows.Count > MaxTotalsItems)
            {
                throw new BusinessRuleViolationException(
                    WarehouseRuleNames.ListTooManyRows,
                    $"Das Journal führt mehr als {MaxTotalsItems} Artikel. Bitte die Artikel einschränken.");
            }

            Merge(result, rows);
            return result;
        }

        foreach (var chunk in StockModelBuilding.InChunks(itemIds))
        {
            Merge(result, await TotalsQuery(Movements, chunk).ToListAsync(ct).ConfigureAwait(false));
        }

        return result;
    }

    /// <summary>
    /// Ohne Artikel und ohne Auftrag grenzt erst die Valuta die Suche ein (Index <c>(tenant_id,
    /// value_date)</c>): dann sind Valuta von und bis Pflicht, höchstens <paramref name="maxRangeDays"/>
    /// Tage (beide eingeschlossen). Mit Artikel oder Auftrag tragen deren Indizes die Suche.
    /// </summary>
    internal static void EnsureBounded(StockMovementFilter filter, int maxRangeDays)
    {
        ArgumentNullException.ThrowIfNull(filter);
        if (filter.ItemId is not null || filter.OrderId is not null)
        {
            return;
        }

        if (filter.ValueFrom is { } from && filter.ValueTo is { } to && ListRange.IsValid(from, to, maxRangeDays))
        {
            return;
        }

        throw new BusinessRuleViolationException(
            WarehouseRuleNames.ListRangeInvalid,
            $"Ohne Artikel oder Auftrag braucht das Journal einen Zeitraum (Valuta von und bis) von höchstens {maxRangeDays} Tagen.");
    }

    /// <summary>Filter des Journals (Valuta über Index <c>(tenant_id, value_date)</c>, Orte über die Ortsindizes).</summary>
    internal static IQueryable<StockMovement> ApplyFilter(IQueryable<StockMovement> query, StockMovementFilter filter)
    {
        if (filter.ValueFrom is { } from)
        {
            query = query.Where(movement => movement.ValueDate >= from);
        }

        if (filter.ValueTo is { } to)
        {
            query = query.Where(movement => movement.ValueDate <= to);
        }

        if (filter.Kind is { } kind)
        {
            query = query.Where(movement => movement.Kind == kind);
        }

        if (filter.ItemId is { } itemId)
        {
            query = query.Where(movement => movement.ItemId == itemId);
        }

        if (filter.CustomerId is { } customerId)
        {
            query = query.Where(movement => movement.CustomerId == customerId);
        }

        if (filter.OrderId is { } orderId)
        {
            query = query.Where(movement => movement.OrderId == orderId);
        }

        if (filter.TaskId is { } taskId)
        {
            query = query.Where(movement => movement.TaskId == taskId);
        }

        if (filter.LocationIds is { Count: > 0 } locationIds)
        {
            if (locationIds.Count > StockModelBuilding.MaxIdsPerQuery)
            {
                throw new ArgumentException($"Höchstens {StockModelBuilding.MaxIdsPerQuery} Orte je Abfrage.", nameof(filter));
            }

            var wanted = locationIds.Distinct().ToArray();
            query = query.Where(movement =>
                (movement.FromLocationId != null && wanted.Contains(movement.FromLocationId.Value))
                || (movement.ToLocationId != null && wanted.Contains(movement.ToLocationId.Value)));
        }

        return query;
    }

    /// <summary>Eine Seite nach Valuta, Buchungszeit, Zeile.</summary>
    internal static IQueryable<StockMovement> Page(IQueryable<StockMovement> query, int skip, int take) =>
        query
            .OrderBy(movement => movement.ValueDate)
            .ThenBy(movement => movement.BookedAt)
            .ThenBy(movement => movement.LineNumber)
            .ThenBy(movement => movement.Id)
            .Skip(skip)
            .Take(take);

    /// <summary>Bewegungen mit Valuta nach dem Stichtag (R-L50); eine Zeile mehr als erlaubt zeigt die Überschreitung.</summary>
    internal static IQueryable<MovementDelta> DeltaQuery(IQueryable<StockMovement> query, DateOnly valueDate, Guid[]? itemIds)
    {
        query = itemIds is null
            ? query.Where(movement => movement.ValueDate > valueDate)
            : query.Where(movement => itemIds.Contains(movement.ItemId) && movement.ValueDate > valueDate);
        return query
            .OrderBy(movement => movement.ValueDate)
            .ThenBy(movement => movement.Id)
            .Take(MaxDeltaRows + 1)
            .Select(movement => new MovementDelta(
                movement.ItemId,
                movement.Kind,
                movement.Quantity,
                movement.ValueDate,
                movement.FromLocationId,
                movement.ToLocationId));
    }

    /// <summary>
    /// Einlagerungen − Auslagerungen je Artikel; Umlagerungen neutral (R-L50, F-L34). Liest nur Spalten
    /// des Index <c>(tenant_id, item_id, value_date)</c> mit <c>kind</c>, <c>quantity</c>; eine Zeile mehr
    /// als erlaubt zeigt die Überschreitung.
    /// </summary>
    internal static IQueryable<KeyValuePair<Guid, decimal>> TotalsQuery(IQueryable<StockMovement> query, Guid[]? itemIds)
    {
        if (itemIds is not null)
        {
            query = query.Where(movement => itemIds.Contains(movement.ItemId));
        }

        return query
            .Where(movement => movement.Kind == StockMovementKind.Inbound || movement.Kind == StockMovementKind.Outbound)
            .GroupBy(movement => movement.ItemId)
            .Select(group => new
            {
                ItemId = group.Key,
                Total = group.Sum(movement => movement.Kind == StockMovementKind.Inbound ? movement.Quantity : -movement.Quantity),
            })
            .OrderBy(row => row.ItemId)
            .Take(MaxTotalsItems + 1)
            .Select(row => new KeyValuePair<Guid, decimal>(row.ItemId, row.Total));
    }

    private static void Merge(Dictionary<Guid, decimal> target, IEnumerable<KeyValuePair<Guid, decimal>> rows)
    {
        foreach (var (itemId, total) in rows)
        {
            target[itemId] = target.GetValueOrDefault(itemId) + total;
        }
    }

    private static void EnsureDeltaLimit(int count)
    {
        if (count > MaxDeltaRows)
        {
            throw new BusinessRuleViolationException(
                WarehouseRuleNames.ListTooManyRows,
                $"Nach dem Stichtag liegen mehr als {MaxDeltaRows} Bewegungen. Bitte einen späteren Stichtag oder weniger Artikel wählen.");
        }
    }
}
