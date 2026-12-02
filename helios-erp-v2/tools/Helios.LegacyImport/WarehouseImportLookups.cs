using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Counters;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Microsoft.EntityFrameworkCore;

namespace Helios.LegacyImport;

// Nachschlagetabellen der Übernahme des Lagers (Paket LU). Orte, Bestände und Inventurläufe sind klein
// und liegen als Ganzes im Speicher, jede Abfrage mit Obergrenze (bei Überschreitung Abbruch, bevor etwas
// gespeichert wird); Bewegungen und Auftragspositionen werden je Block über den alten Schlüssel
// nachgeschlagen (eindeutige Indizes (tenant_id, legacy_id)).

/// <summary>Eine übernommene Auftragsposition mit Auftrag und Etappe.</summary>
internal sealed record WarehousePositionTarget(Guid Id, Guid OrderId, Guid TaskId, bool IsDeleted);

internal static class WarehouseImportLookups
{
    /// <summary>Höchstens so viele Orte je Mandant (wie die Obergrenze des Baums im Lager).</summary>
    public const int MaxLocations = 50_000;

    /// <summary>Höchstens so viele Bestandszeilen je Mandant beim Abgleich der Übernahme.</summary>
    public const int MaxBalances = 500_000;

    /// <summary>Höchstens so viele Inventurläufe je Mandant beim Abgleich der Übernahme.</summary>
    public const int MaxInventoryRuns = 10_000;

    /// <summary>Alle Orte des Mandanten (auch gelöschte), verfolgt: übergeordnete Orte neuer Zuordnungen.</summary>
    public static async Task<List<StorageLocation>> TrackedLocationsAsync(WarehouseDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var locations = await context.Set<StorageLocation>()
            .IgnoreQueryFilters()
            .Where(location => location.TenantId == tenantId)
            .OrderBy(location => location.Id)
            .Take(MaxLocations + 1)
            .ToListAsync(cancellationToken);
        return Limit(locations, MaxLocations, "Orte");
    }

    /// <summary>Alle Orte des Mandanten (auch gelöschte) als Index nach Zuordnung und Stammzeile.</summary>
    public static async Task<WarehouseLocationIndex> LocationIndexAsync(WarehouseDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var entries = await context.Set<StorageLocation>()
            .IgnoreQueryFilters()
            .IgnoreAutoIncludes()
            .AsNoTracking()
            .Where(location => location.TenantId == tenantId)
            .OrderBy(location => location.Id)
            .Take(MaxLocations + 1)
            .Select(location => new WarehouseLocationEntry(
                location.Id,
                location.ParentId,
                location.Kind,
                location.Name,
                location.Number,
                location.IsBonded,
                location.IsFreeZone,
                location.IsCheckedIn,
                location.IsDeleted,
                location.LegacyMappingId,
                location.LegacyElementId))
            .ToListAsync(cancellationToken);
        return new WarehouseLocationIndex(Limit(entries, MaxLocations, "Orte"));
    }

    /// <summary>Artikel nach altem Schlüssel (auch gelöschte).</summary>
    public static async Task<IReadOnlyDictionary<int, Guid>> ItemsAsync(ItemDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var items = await context.Set<ItemDefinition>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(item => item.TenantId == tenantId && item.LegacyId != null)
            .Select(item => new { item.Id, LegacyId = item.LegacyId!.Value })
            .ToListAsync(cancellationToken);
        var map = new Dictionary<int, Guid>(items.Count);
        foreach (var item in items)
        {
            map.TryAdd(item.LegacyId, item.Id.Value);
        }

        return map;
    }

    /// <summary>(Ort, Artikel) der bestehenden Bestandszeilen des Mandanten (Index (tenant_id, location_id, item_id)).</summary>
    public static async Task<HashSet<(StorageLocationId LocationId, Guid ItemId)>> BalanceKeysAsync(WarehouseDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var keys = await context.Set<StockBalance>()
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(balance => balance.TenantId == tenantId)
            .OrderBy(balance => balance.LocationId)
            .ThenBy(balance => balance.ItemId)
            .Take(MaxBalances + 1)
            .Select(balance => new { balance.LocationId, balance.ItemId })
            .ToListAsync(cancellationToken);
        return [.. Limit(keys, MaxBalances, "Bestandszeilen").Select(key => (key.LocationId, key.ItemId))];
    }

    /// <summary>Alte Schlüssel bereits übernommener Bewegungen eines Blocks (Index (tenant_id, legacy_id)).</summary>
    public static async Task<IReadOnlySet<int>> ExistingMovementsAsync(WarehouseDbContext context, Guid tenantId, IReadOnlyCollection<int> legacyIds, CancellationToken cancellationToken)
    {
        if (legacyIds.Count == 0)
        {
            return new HashSet<int>();
        }

        var wanted = legacyIds.ToList();
        var found = await context.Set<StockMovement>()
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(movement => movement.TenantId == tenantId && movement.LegacyId != null && wanted.Contains(movement.LegacyId!.Value))
            .Select(movement => movement.LegacyId!.Value)
            .ToListAsync(cancellationToken);
        return found.ToHashSet();
    }

    /// <summary>Auftragspositionen eines Blocks nach altem Schlüssel, mit Auftrag und Etappe (auch gelöschte; Index (tenant_id, legacy_id)).</summary>
    public static async Task<IReadOnlyDictionary<int, WarehousePositionTarget>> PositionsAsync(
        OrderDbContext context,
        Guid tenantId,
        IReadOnlyCollection<int> legacyIds,
        CancellationToken cancellationToken)
    {
        var map = new Dictionary<int, WarehousePositionTarget>(legacyIds.Count);
        if (legacyIds.Count == 0)
        {
            return map;
        }

        var wanted = legacyIds.ToList();
        var rows = await context.Set<OrderPosition>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(position => position.TenantId == tenantId && position.LegacyId != null && wanted.Contains(position.LegacyId!.Value))
            .Select(position => new { position.Id, LegacyId = position.LegacyId!.Value, position.OrderId, position.TaskId, position.IsDeleted })
            .ToListAsync(cancellationToken);
        foreach (var position in rows)
        {
            map.TryAdd(position.LegacyId, new WarehousePositionTarget(position.Id.Value, position.OrderId.Value, position.TaskId.Value, position.IsDeleted));
        }

        return map;
    }

    /// <summary>Alle Inventurläufe des Mandanten (auch gelöschte) mit Zählungen und Zeilen, verfolgt.</summary>
    public static async Task<List<InventoryRun>> TrackedInventoryRunsAsync(WarehouseDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var runs = await context.Set<InventoryRun>()
            .IgnoreQueryFilters()
            .Where(run => run.TenantId == tenantId)
            .OrderBy(run => run.Number)
            .Take(MaxInventoryRuns + 1)
            .Include(run => run.Counts)
            .Include(run => run.Lines)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        return Limit(runs, MaxInventoryRuns, "Inventurläufe");
    }

    /// <summary>Höchste Nummer eines Inventurlaufs des Mandanten (auch gelöschter; Index (tenant_id, number)), sonst 0.</summary>
    public static async Task<long> HighestInventoryNumberAsync(WarehouseDbContext context, Guid tenantId, CancellationToken cancellationToken) =>
        await context.Set<InventoryRun>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(run => run.TenantId == tenantId)
            .MaxAsync(run => (int?)run.Number, cancellationToken) ?? 0;

    /// <summary>Stand des Zählers <c>inventory-number</c>; <c>null</c> = keiner (Primärschlüssel (tenant_id, key)).</summary>
    public static Task<long?> InventoryCounterAsync(WarehouseDbContext context, Guid tenantId, CancellationToken cancellationToken) =>
        context.Set<WarehouseCounter>()
            .AsNoTracking()
            .Where(counter => counter.TenantId == tenantId && counter.Key == WarehouseCounterKeys.InventoryNumber)
            .Select(counter => (long?)counter.Value)
            .FirstOrDefaultAsync(cancellationToken);

    private static List<T> Limit<T>(List<T> rows, int max, string what) =>
        rows.Count <= max
            ? rows
            : throw new InvalidDataException($"Der Mandant hat mehr als {max} {what}; die Übernahme ist dafür nicht ausgelegt.");
}
