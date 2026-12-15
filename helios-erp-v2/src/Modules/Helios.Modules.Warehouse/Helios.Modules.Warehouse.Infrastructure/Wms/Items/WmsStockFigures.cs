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

    /// <summary>Menge je Artikel.</summary>
    internal sealed record ItemQuantity(Guid ItemId, decimal Quantity);

    /// <summary>Menge je Kundenartikel.</summary>
    internal sealed record TypedItemQuantity(WmsItemId ItemId, decimal Quantity);
}
