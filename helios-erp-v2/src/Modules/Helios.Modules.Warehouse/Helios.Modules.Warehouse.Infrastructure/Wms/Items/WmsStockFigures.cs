using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Items;

/// <summary>Bestand, reserviert und verfügbar eines Kundenartikels (WR-62).</summary>
/// <param name="InStock">Summe der Bestandszeilen (<c>stock_balances</c>).</param>
/// <param name="Reserved">Σ max(Menge − geliefert, 0) der Auslagerungs-Zeilen im Stand unter 25.</param>
internal readonly record struct WmsStockFigure(decimal InStock, decimal Reserved)
{
    /// <summary>Verfügbar = Bestand − reserviert (kann negativ sein, wenn mehr reserviert als vorhanden ist).</summary>
    public decimal Available => InStock - Reserved;
}

/// <summary>
/// Liest Bestand und Reservierung je Kundenartikel (WR-62) in Blöcken zu höchstens 200 Ids: Bestand über den Index
/// <c>stock_balances (tenant_id, item_id)</c>, Reservierung über <c>wms_order_lines (tenant_id, item_id,
/// processing_state)</c>; nur Zeilen nicht gelöschter WMS-Aufträge.
/// </summary>
internal sealed class WmsStockFigures(WarehouseDbContext context)
{
    /// <summary>Höchstens so viele Ids je Abfrage.</summary>
    public const int Chunk = 200;

    /// <summary>Die Zahlen je Kundenartikel; Artikel ohne Bestand und Reservierung fehlen (= 0).</summary>
    public async Task<IReadOnlyDictionary<Guid, WmsStockFigure>> ForItemsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        var stock = new Dictionary<Guid, decimal>();
        var reserved = new Dictionary<Guid, decimal>();
        foreach (var chunk in itemIds.Where(id => id != Guid.Empty).Distinct().Chunk(Chunk))
        {
            foreach (var row in await StockQuery(context.Set<StockBalance>(), chunk).ToListAsync(ct).ConfigureAwait(false))
            {
                stock[row.ItemId] = row.Quantity;
            }

            var typed = chunk.Select(WmsItemId.From).ToArray();
            var rows = await ReservedQuery(context.Set<WmsOrderLine>(), context.Set<WmsOrder>(), typed).ToListAsync(ct).ConfigureAwait(false);
            foreach (var row in rows)
            {
                reserved[row.ItemId.Value] = row.Quantity;
            }
        }

        return stock.Keys.Union(reserved.Keys).ToDictionary(
            id => id,
            id => new WmsStockFigure(stock.GetValueOrDefault(id), reserved.GetValueOrDefault(id)));
    }

    /// <summary>Ein Kundenartikel der Liste hat Bestand (Löschsperre WR-04, WR-14).</summary>
    public async Task<bool> AnyStockAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        foreach (var chunk in itemIds.Where(id => id != Guid.Empty).Distinct().Chunk(Chunk))
        {
            if (await AnyStockQuery(context.Set<StockBalance>(), chunk).AnyAsync(ct).ConfigureAwait(false))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Bestand der Mengenartikel (Kundenartikel ohne Seriennummern, auch gelöschte) an Orten unter einem Lagerhaus ohne
    /// «Reparatur», je Artikel (Original <c>udf_ITEM_GetItemStockQty.sql:37-52</c>: nur Bestand mit Lagerhaus,
    /// <c>INNER JOIN tblWarehouse W</c> und <c>W.IsRepair = 0</c>). Bestand unter einem Reparaturlager und in Containern
    /// oder Liftvans «nicht im Lager» zählt nicht. Jeder Mengenartikel der Liste erhält einen Eintrag (0 ohne solchen
    /// Bestand); Artikel mit Seriennummern fehlen. Je Block zu höchstens <see cref="Chunk"/> Artikeln eine Abfrage über den
    /// Schlüssel von <c>wms_items</c> und eine über <c>stock_balances (tenant_id, item_id)</c> mit den Vorfahren des Orts
    /// über den Schlüssel von <c>storage_locations</c>.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, decimal>> WarehouseStockOfQuantityItemsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        var result = new Dictionary<Guid, decimal>();
        var ids = itemIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        if (ids.Length == 0)
        {
            return result;
        }

        var tenantId = context.CurrentTenantId;
        var items = context.Set<WmsItem>().IgnoreQueryFilters().Where(item => item.TenantId == tenantId);
        var locations = context.Set<StorageLocation>().IgnoreQueryFilters().Where(location => location.TenantId == tenantId);
        foreach (var chunk in ids.Chunk(Chunk))
        {
            var typed = chunk.Select(WmsItemId.From).ToArray();
            var quantityItems = await QuantityItemsQuery(items, typed).ToListAsync(ct).ConfigureAwait(false);
            if (quantityItems.Count == 0)
            {
                continue;
            }

            Guid[] quantityIds = [.. quantityItems.Select(id => id.Value)];
            foreach (var id in quantityIds)
            {
                result[id] = 0m;
            }

            var rows = await WarehouseStockQuery(context.Set<StockBalance>(), locations, quantityIds).ToListAsync(ct).ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[row.ItemId] = row.Quantity;
            }
        }

        return result;
    }

    /// <summary>Bestand je Artikel (Summe über die Orte).</summary>
    internal static IQueryable<ItemQuantity> StockQuery(IQueryable<StockBalance> balances, Guid[] itemIds) =>
        balances.AsNoTracking()
            .Where(balance => itemIds.Contains(balance.ItemId))
            .GroupBy(balance => balance.ItemId)
            .Select(group => new ItemQuantity(group.Key, group.Sum(balance => balance.Quantity)));

    /// <summary>Bestandszeilen der Artikel mit Menge &gt; 0.</summary>
    internal static IQueryable<StockBalance> AnyStockQuery(IQueryable<StockBalance> balances, Guid[] itemIds) =>
        balances.AsNoTracking().Where(balance => itemIds.Contains(balance.ItemId) && balance.Quantity > 0m);

    /// <summary>
    /// WR-62: Σ max(Menge − geliefert, 0) der Zeilen der Richtung «Auslagern» (Auftragsart 1) im Stand unter 25
    /// nicht gelöschter WMS-Aufträge, je Artikel.
    /// </summary>
    internal static IQueryable<TypedItemQuantity> ReservedQuery(IQueryable<WmsOrderLine> lines, IQueryable<WmsOrder> orders, WmsItemId[] itemIds) =>
        lines.AsNoTracking()
            .Where(line => itemIds.Contains(line.ItemId)
                && line.LineTypeNumber == WmsLineTypes.Issue
                && line.ProcessingState < WmsProcessingState.Completed
                && orders.Any(order => order.Id == line.WmsOrderId))
            .GroupBy(line => line.ItemId)
            .Select(group => new TypedItemQuantity(
                group.Key,
                group.Sum(line => line.Quantity > line.DeliveredQuantity ? line.Quantity - line.DeliveredQuantity : 0m)));

    /// <summary>Die Mengenartikel (ohne Seriennummern) unter den Kundenartikeln.</summary>
    internal static IQueryable<WmsItemId> QuantityItemsQuery(IQueryable<WmsItem> items, WmsItemId[] itemIds) =>
        items.AsNoTracking()
            .Where(item => itemIds.Contains(item.Id) && !item.HasSerialNumbers)
            .Select(item => item.Id);

    /// <summary>
    /// Bestand der Artikel an Orten unter einem Lagerhaus ohne «Reparatur», je Artikel. «Reparatur» steht nur am Lagerhaus,
    /// der obersten Ebene (<c>StorageLocation.IsRepair</c>); gesucht wird darum unter den Vorfahren des Bestandsorts
    /// bis zur tiefsten Kette des Baums (Liftvan → Container → Fach → Gestell → Stockwerk → Lagerhaus), je über den
    /// Schlüssel, ein Lagerhaus ohne «Reparatur». Ein Container oder Liftvan «nicht im Lager» hat kein Lagerhaus über
    /// sich und zählt nicht. Das Original prüft nur die feste Kette Fach → Gestell → Stockwerk → Lagerhaus
    /// (<c>udf_ITEM_GetItemStockQty.sql:40-46</c>) und verfehlt so Bestand in Containern und Liftvans unter einem Fach.
    /// </summary>
    internal static IQueryable<ItemQuantity> WarehouseStockQuery(IQueryable<StockBalance> balances, IQueryable<StorageLocation> locations, Guid[] itemIds) =>
        from balance in balances.AsNoTracking()
        where itemIds.Contains(balance.ItemId)
        join l0 in locations.AsNoTracking() on balance.LocationId equals l0.Id
        join l1 in locations.AsNoTracking() on l0.ParentId equals (StorageLocationId?)l1.Id into parents1
        from l1 in parents1.DefaultIfEmpty()
        join l2 in locations.AsNoTracking() on (l1 == null ? null : l1.ParentId) equals (StorageLocationId?)l2.Id into parents2
        from l2 in parents2.DefaultIfEmpty()
        join l3 in locations.AsNoTracking() on (l2 == null ? null : l2.ParentId) equals (StorageLocationId?)l3.Id into parents3
        from l3 in parents3.DefaultIfEmpty()
        join l4 in locations.AsNoTracking() on (l3 == null ? null : l3.ParentId) equals (StorageLocationId?)l4.Id into parents4
        from l4 in parents4.DefaultIfEmpty()
        join l5 in locations.AsNoTracking() on (l4 == null ? null : l4.ParentId) equals (StorageLocationId?)l5.Id into parents5
        from l5 in parents5.DefaultIfEmpty()
        where (l1 != null && l1.Kind == StorageLocationKind.Warehouse && !l1.IsRepair)
            || (l2 != null && l2.Kind == StorageLocationKind.Warehouse && !l2.IsRepair)
            || (l3 != null && l3.Kind == StorageLocationKind.Warehouse && !l3.IsRepair)
            || (l4 != null && l4.Kind == StorageLocationKind.Warehouse && !l4.IsRepair)
            || (l5 != null && l5.Kind == StorageLocationKind.Warehouse && !l5.IsRepair)
        group balance by balance.ItemId into grouped
        select new ItemQuantity(grouped.Key, grouped.Sum(balance => balance.Quantity));

    /// <summary>Menge je Artikel.</summary>
    internal sealed record ItemQuantity(Guid ItemId, decimal Quantity);

    /// <summary>Menge je Kundenartikel.</summary>
    internal sealed record TypedItemQuantity(WmsItemId ItemId, decimal Quantity);
}

/// <summary>
/// <see cref="IWmsAvailableStock"/> («Verfügbar» der Kundenartikel-Zeilen, WR-M42): Bestand aller Orte und Reservierung
/// (WR-62) aus <see cref="WmsStockFigures.ForItemsAsync"/>; bei Mengenartikeln zählt nur der Bestand unter einem Lagerhaus
/// ohne «Reparatur» (<see cref="WmsStockFigures.WarehouseStockOfQuantityItemsAsync"/>; Original
/// <c>udf_ITEM_GetItemStockQty</c>).
/// </summary>
internal sealed class WmsAvailableStock(WarehouseDbContext context) : IWmsAvailableStock
{
    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, WmsItemStock>> GetAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        var figures = new WmsStockFigures(context);
        var all = await figures.ForItemsAsync(itemIds, cancellationToken).ConfigureAwait(false);
        var inWarehouses = await figures.WarehouseStockOfQuantityItemsAsync(WithStock(all), cancellationToken).ConfigureAwait(false);
        return Combine(all, inWarehouses);
    }

    /// <summary>Nur Artikel mit Bestand brauchen die Abfrage über die Orte; ohne Bestand bleibt es bei 0.</summary>
    internal static Guid[] WithStock(IReadOnlyDictionary<Guid, WmsStockFigure> figures) =>
        [.. figures.Where(pair => pair.Value.InStock != 0m).Select(pair => pair.Key)];

    /// <summary>
    /// Mengenartikel (mit Eintrag in <paramref name="quantityItemStock"/>): Bestand unter Lagerhäusern ohne «Reparatur»;
    /// Artikel mit Seriennummern: Bestand aller Orte (Original <c>:54-65</c> zählt die Seriennummern im Zustand 1 und 2
    /// ohne Lagerfilter). Die Reservierung bleibt.
    /// </summary>
    internal static IReadOnlyDictionary<Guid, WmsItemStock> Combine(
        IReadOnlyDictionary<Guid, WmsStockFigure> figures,
        IReadOnlyDictionary<Guid, decimal> quantityItemStock) =>
        figures.ToDictionary(
            pair => pair.Key,
            pair => new WmsItemStock(
                quantityItemStock.TryGetValue(pair.Key, out var inWarehouses) ? inWarehouses : pair.Value.InStock,
                pair.Value.Reserved));
}
