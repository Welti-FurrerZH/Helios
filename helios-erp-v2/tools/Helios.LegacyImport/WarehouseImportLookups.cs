using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Domain.Calculation;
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

/// <summary>Eine Auftragsposition, wie <see cref="WarehouseImportLookups.PositionsQuery"/> sie liest.</summary>
internal sealed record WarehousePositionRow(OrderPositionId Id, int LegacyId, OrderEntryId OrderId, OrderTaskId TaskId, bool IsDeleted);

/// <summary>Ein übernommener Artikel mit altem Schlüssel.</summary>
internal sealed record WarehouseImportItem(ItemId Id, int LegacyId);

/// <summary>VL-3: Anzahl Positionen je Art der Artikelgruppe und Status.</summary>
/// <param name="GroupTypeNumber">1 Verkauf, 3 Miete (ohne Lagermiete).</param>
/// <param name="Status">15 erfasst oder 20 Rüstschein gedruckt.</param>
/// <param name="Positions">Anzahl nicht gelöschter Positionen.</param>
internal sealed record WarehouseBillingCount(int GroupTypeNumber, int Status, int Positions);

internal static class WarehouseImportLookups
{
    /// <summary>Höchstens so viele Orte je Mandant (wie die Obergrenze des Baums im Lager).</summary>
    public const int MaxLocations = 50_000;

    /// <summary>Höchstens so viele Bestandszeilen je Mandant beim Abgleich der Übernahme.</summary>
    public const int MaxBalances = 500_000;

    /// <summary>Höchstens so viele Inventurläufe je Mandant beim Abgleich der Übernahme.</summary>
    public const int MaxInventoryRuns = 10_000;

    /// <summary>Höchstens so viele übernommene Artikel je Mandant (Altsystem: 840).</summary>
    public const int MaxItems = 100_000;

    /// <summary>VL-3: Etappen mit einem Datum in so vielen Tagen bis heute (Entwurf Lager 7 «Prüfung im Bericht»).</summary>
    public const int BillingCheckDays = 90;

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
        var items = Limit(await ItemsQuery(context, tenantId).ToListAsync(cancellationToken), MaxItems, "übernommene Artikel");
        var map = new Dictionary<int, Guid>(items.Count);
        foreach (var item in items)
        {
            map.TryAdd(item.LegacyId, item.Id.Value);
        }

        return map;
    }

    /// <summary>Abfrage von <see cref="ItemsAsync"/>: begrenzt, nach altem Schlüssel sortiert (Index (tenant_id, legacy_id)).</summary>
    internal static IQueryable<WarehouseImportItem> ItemsQuery(ItemDbContext context, Guid tenantId) =>
        context.Set<ItemDefinition>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(item => item.TenantId == tenantId && item.LegacyId != null)
            .OrderBy(item => item.LegacyId)
            .Take(MaxItems + 1)
            .Select(item => new WarehouseImportItem(item.Id, item.LegacyId!.Value));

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

        var found = await ExistingMovementsQuery(context, tenantId, legacyIds).ToListAsync(cancellationToken);
        return found.ToHashSet();
    }

    /// <summary>
    /// Abfrage von <see cref="ExistingMovementsAsync"/>: die Schlüssel eines Blocks als ein Listen-Parameter
    /// (<c>= ANY</c>); höchstens so viele Zeilen wie Schlüssel, weil (tenant_id, legacy_id) eindeutig ist.
    /// </summary>
    internal static IQueryable<int> ExistingMovementsQuery(WarehouseDbContext context, Guid tenantId, IReadOnlyCollection<int> legacyIds)
    {
        var wanted = legacyIds.ToList();
        return context.Set<StockMovement>()
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(movement => movement.TenantId == tenantId && movement.LegacyId != null && wanted.Contains(movement.LegacyId!.Value))
            .Select(movement => movement.LegacyId!.Value);
    }

    /// <summary>
    /// Es gibt schon Bewegungen aus Helios (Herkunft nicht «Übernahme»): dann darf <c>warehouse-stock</c> nicht mehr
    /// laufen. Höchstens eine Zeile; ohne den Index (tenant_id) WHERE origin &lt;&gt; 9 ein Durchlauf der Tabelle.
    /// </summary>
    public static Task<bool> HasOwnMovementsAsync(WarehouseDbContext context, Guid tenantId, CancellationToken cancellationToken) =>
        OwnMovementsQuery(context, tenantId).AnyAsync(cancellationToken);

    /// <summary>Abfrage von <see cref="HasOwnMovementsAsync"/>.</summary>
    internal static IQueryable<StockMovementId> OwnMovementsQuery(WarehouseDbContext context, Guid tenantId) =>
        context.Set<StockMovement>()
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(movement => movement.TenantId == tenantId && movement.Origin != StockMovementOrigin.Migration)
            .Select(movement => movement.Id);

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

        var rows = await PositionsQuery(context, tenantId, legacyIds).ToListAsync(cancellationToken);
        foreach (var position in rows)
        {
            map.TryAdd(position.LegacyId, new WarehousePositionTarget(position.Id.Value, position.OrderId.Value, position.TaskId.Value, position.IsDeleted));
        }

        return map;
    }

    /// <summary>
    /// Abfrage von <see cref="PositionsAsync"/>: die Schlüssel eines Blocks als ein Listen-Parameter über den
    /// Index (tenant_id, legacy_id) der 1,25 Mio. Positionen; höchstens so viele Zeilen wie Schlüssel.
    /// </summary>
    internal static IQueryable<WarehousePositionRow> PositionsQuery(OrderDbContext context, Guid tenantId, IReadOnlyCollection<int> legacyIds)
    {
        var wanted = legacyIds.ToList();
        return context.Set<OrderPosition>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(position => position.TenantId == tenantId && position.LegacyId != null && wanted.Contains(position.LegacyId!.Value))
            .Select(position => new WarehousePositionRow(position.Id, position.LegacyId!.Value, position.OrderId, position.TaskId, position.IsDeleted));
    }

    /// <summary>
    /// VL-3 (Entwurf Lager 7 «Prüfung im Bericht»): Positionen Verkauf und Miete ohne Lagermiete im Status 15 oder 20
    /// an nicht gelöschten Etappen mit Datum von <paramref name="dateFrom"/> bis <paramref name="dateTo"/>, je Art und Status.
    /// Diese wären nach der Umstellung auf 21 erst nach Auslagerung oder Lieferscheindruck fakturierbar.
    /// </summary>
    public static async Task<IReadOnlyList<WarehouseBillingCount>> BillingCheckAsync(
        OrderDbContext context,
        Guid tenantId,
        DateOnly dateFrom,
        DateOnly dateTo,
        CancellationToken cancellationToken) =>
        await BillingCheckQuery(context, tenantId, dateFrom, dateTo).ToListAsync(cancellationToken);

    /// <summary>
    /// Abfrage von <see cref="BillingCheckAsync"/>: die Etappen über den Index (tenant_id, date_from), ihre Positionen
    /// über den Index (task_id); höchstens vier Zeilen (zwei Arten, zwei Status).
    /// </summary>
    internal static IQueryable<WarehouseBillingCount> BillingCheckQuery(OrderDbContext context, Guid tenantId, DateOnly dateFrom, DateOnly dateTo) =>
        from task in context.Set<OrderTask>().IgnoreQueryFilters().AsNoTracking()
        join position in context.Set<OrderPosition>().IgnoreQueryFilters().AsNoTracking() on task.Id equals position.TaskId
        where task.TenantId == tenantId
            && !task.IsDeleted
            && task.DateFrom >= dateFrom
            && task.DateFrom <= dateTo
            && position.TenantId == tenantId
            && !position.IsDeleted
            && (position.Status == OrderStatusRules.Captured || position.Status == OrderStatusRules.Ready)
            && (position.GroupTypeNumber == InvoicingRules.SalesGroupTypeNumber
                || (position.GroupTypeNumber == InvoicingRules.RentGroupTypeNumber && !position.IsWarehouseRent))
        group position by new { position.GroupTypeNumber, position.Status } into grouped
        orderby grouped.Key.GroupTypeNumber, grouped.Key.Status
        select new WarehouseBillingCount(grouped.Key.GroupTypeNumber, grouped.Key.Status, grouped.Count());

    /// <summary>Alle Inventurläufe des Mandanten (auch gelöschte) mit Zählungen und Zeilen, verfolgt.</summary>
    public static async Task<List<InventoryRun>> TrackedInventoryRunsAsync(WarehouseDbContext context, Guid tenantId, CancellationToken cancellationToken) =>
        Limit(await TrackedInventoryRunsQuery(context, tenantId).ToListAsync(cancellationToken), MaxInventoryRuns, "Inventurläufe");

    /// <summary>
    /// Abfrage von <see cref="TrackedInventoryRunsAsync"/>: begrenzt nach Nummer (Index (tenant_id, number)); Zählungen
    /// und Zeilen in eigenen Abfragen (geteilt), damit die Läufe nicht je Zählung wiederholt werden.
    /// </summary>
    internal static IQueryable<InventoryRun> TrackedInventoryRunsQuery(WarehouseDbContext context, Guid tenantId) =>
        context.Set<InventoryRun>()
            .IgnoreQueryFilters()
            .Where(run => run.TenantId == tenantId)
            .OrderBy(run => run.Number)
            .Take(MaxInventoryRuns + 1)
            .Include(run => run.Counts)
            .Include(run => run.Lines)
            .AsSplitQuery();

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
