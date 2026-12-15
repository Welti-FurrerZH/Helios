using Helios.Modules.Warehouse.Application.Wms.Pricing;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Pricing;

/// <summary>
/// Liest Preismodell, Distanzen, Auftragsarten und Zeilen der Schrittkosten ohne Verfolgung (Paket WS). Das Preismodell
/// lädt mit seinen Teilen (wenige hundert Zeilen je Lagerkunde); die Zeilen der Schrittkosten in Blöcken zu 200 Etappen.
/// </summary>
internal sealed class WmsPricingStore(WarehouseDbContext context) : IWmsPricingStore
{
    /// <summary>Höchstens so viele Ids je Abfrage.</summary>
    public const int Chunk = 200;

    public Task<WmsPriceModel?> FindModelAsync(Guid clientId, CancellationToken ct) =>
        ModelQuery(context.Set<WmsPriceModel>(), WmsClientId.From(clientId)).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<WmsPriceDistance>> ListDistancesAsync(Guid clientId, CancellationToken ct) =>
        await DistancesQuery(context.Set<WmsPriceDistance>(), WmsClientId.From(clientId)).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<WmsLineType>> ListLineTypesAsync(CancellationToken ct) =>
        await context.Set<WmsLineType>().AsNoTracking().OrderBy(type => type.Number).Take(WmsPricingLimits.MaxParts).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> ListOrderIdsAsync(Guid clientId, int maxRows, CancellationToken ct) =>
        await OrderIdsQuery(context.Set<WmsOrder>(), WmsClientId.From(clientId), maxRows).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<WmsStepCostLine>> ListStepCostLinesAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        var lines = new List<LineRow>();
        foreach (var chunk in taskIds.Where(id => id != Guid.Empty).Distinct().Chunk(Chunk))
        {
            lines.AddRange(await StepCostLinesQuery(context.Set<WmsOrderLine>(), context.Set<WmsOrder>(), chunk).ToListAsync(ct).ConfigureAwait(false));
        }

        var categories = new Dictionary<WmsItemId, WmsItemCategoryId?>();
        foreach (var chunk in lines.Select(line => line.ItemId).Distinct().Chunk(Chunk))
        {
            foreach (var row in await CategoriesQuery(context.Set<WmsItem>(), context.CurrentTenantId, chunk).ToListAsync(ct).ConfigureAwait(false))
            {
                categories[row.ItemId] = row.CategoryId;
            }
        }

        return [.. lines.Select(line => new WmsStepCostLine(
            line.TaskId,
            line.LineId.Value,
            line.ItemId.Value,
            categories.GetValueOrDefault(line.ItemId)?.Value,
            line.LineTypeNumber,
            line.Quantity,
            line.DeliveredQuantity))];
    }

    /// <summary>Das Preismodell des Lagerkunden mit seinen Teilen (geteilte Abfragen).</summary>
    internal static IQueryable<WmsPriceModel> ModelQuery(IQueryable<WmsPriceModel> models, WmsClientId clientId) =>
        models.AsNoTracking()
            .Include(model => model.Steps)
            .Include(model => model.StepGroups)
            .Include(model => model.Prices)
            .AsSplitQuery()
            .Where(model => model.ClientId == clientId)
            .OrderBy(model => model.CreatedAt)
            .ThenBy(model => model.Id);

    /// <summary>Distanzen des Lagerkunden nach «km von», begrenzt.</summary>
    internal static IQueryable<WmsPriceDistance> DistancesQuery(IQueryable<WmsPriceDistance> distances, WmsClientId clientId) =>
        distances.AsNoTracking()
            .Where(distance => distance.ClientId == clientId)
            .OrderBy(distance => distance.KmFrom)
            .ThenBy(distance => distance.Id)
            .Take(WmsPricingLimits.MaxParts);

    /// <summary>Aufträge der nicht gelöschten WMS-Aufträge des Lagerkunden.</summary>
    internal static IQueryable<Guid> OrderIdsQuery(IQueryable<WmsOrder> orders, WmsClientId clientId, int maxRows) =>
        orders.AsNoTracking()
            .Where(order => order.ClientId == clientId)
            .OrderBy(order => order.Id)
            .Select(order => order.OrderId)
            .Take(Math.Max(1, maxRows));

    /// <summary>Zeilen der Etappen nicht gelöschter WMS-Aufträge.</summary>
    internal static IQueryable<LineRow> StepCostLinesQuery(IQueryable<WmsOrderLine> lines, IQueryable<WmsOrder> orders, Guid[] taskIds) =>
        lines.AsNoTracking()
            .Where(line => taskIds.Contains(line.TaskId) && orders.Any(order => order.Id == line.WmsOrderId))
            .OrderBy(line => line.TaskId)
            .ThenBy(line => line.Sequence)
            .Select(line => new LineRow(line.TaskId, line.Id, line.ItemId, line.LineTypeNumber, line.Quantity, line.DeliveredQuantity));

    /// <summary>Kategorie je Kundenartikel (auch gelöschte Artikel: die Zeile bleibt abrechenbar).</summary>
    internal static IQueryable<ItemCategoryRow> CategoriesQuery(IQueryable<WmsItem> items, Guid tenantId, WmsItemId[] itemIds) =>
        items.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(item => item.TenantId == tenantId && itemIds.Contains(item.Id))
            .Select(item => new ItemCategoryRow(item.Id, item.CategoryId));

    /// <summary>Zeile einer Etappe.</summary>
    internal sealed record LineRow(Guid TaskId, WmsOrderLineId LineId, WmsItemId ItemId, int LineTypeNumber, decimal Quantity, decimal DeliveredQuantity);

    /// <summary>Kategorie eines Kundenartikels.</summary>
    internal sealed record ItemCategoryRow(WmsItemId ItemId, WmsItemCategoryId? CategoryId);
}
