using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Common;

namespace Helios.Api.Integration.Warehouse.Wms.Core;

/// <summary>
/// <see cref="IWarehouseItemCatalog"/> mit Kundenartikeln (Entwurf «WMS-Kern» 6.3, E-1): Ids aus <c>wms_items</c> liest
/// <see cref="IWmsItemReader"/>, alle übrigen Ids der Adapter des Moduls Artikel. Die Reihenfolge der Eingabe bleibt.
/// Kundenartikel sind immer auflösbar; gelöschte Kundenartikel kommen als nicht aktiv zurück, damit alte Bewegungen
/// ihren Namen behalten.
/// </summary>
internal sealed class WmsItemCatalogDecorator(IWarehouseItemCatalog inner, IWmsItemReader wmsItems) : IWarehouseItemCatalog
{
    public bool IsAvailable => true;

    public async Task<IReadOnlyList<WarehouseItem>> GetManyAsync(IReadOnlyCollection<Guid> itemIds, string language, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        var ids = itemIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var found = new Dictionary<Guid, WarehouseItem>();
        foreach (var chunk in ids.Chunk(WmsCatalogLimits.ReaderChunk))
        {
            foreach (var item in await wmsItems.GetManyAsync(chunk, language, cancellationToken).ConfigureAwait(false))
            {
                found.TryAdd(item.ItemId, Map(item));
            }
        }

        var rest = ids.Where(id => !found.ContainsKey(id)).ToList();
        if (rest.Count > 0 && inner.IsAvailable)
        {
            foreach (var item in await inner.GetManyAsync(rest, language, cancellationToken).ConfigureAwait(false))
            {
                found.TryAdd(item.Id, item);
            }
        }

        return ids.Where(found.ContainsKey).Select(id => found[id]).ToList();
    }

    /// <summary>Kundenartikel als Artikel des Lagers: kein Mietartikel, kein Hilfsartikel, Ids des WMS-Stamms.</summary>
    internal static WarehouseItem Map(WmsItemSummary item) => new(
        item.ItemId,
        item.Number,
        item.Name,
        item.GroupTypeNumber,
        false,
        item.GroupId,
        item.CategoryId,
        item.HasSerialNumbers,
        false,
        item.IsWarehouseBox,
        item.IsActive && !item.IsDeleted);
}

/// <summary>Grenzen des Katalog-Dekorators.</summary>
internal static class WmsCatalogLimits
{
    /// <summary>Höchstens so viele Ids je Aufruf des Lesers.</summary>
    public const int ReaderChunk = 500;
}
