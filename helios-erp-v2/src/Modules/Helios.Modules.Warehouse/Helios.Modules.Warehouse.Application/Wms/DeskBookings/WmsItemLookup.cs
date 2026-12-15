using Helios.Modules.Warehouse.Application.Wms.Common;

namespace Helios.Modules.Warehouse.Application.Wms.DeskBookings;

/// <summary>Liest Kundenartikel über <see cref="IWmsItemReader"/> in Teilen (für die zwei vorgeschalteten Schritte und die Handbuchung).</summary>
internal static class WmsItemLookup
{
    /// <summary>Höchstens so viele Artikel je Aufruf des Lesers.</summary>
    public const int ChunkSize = 200;

    /// <summary>Die Kundenartikel unter den Ids (Artikel des Moduls Artikel fehlen im Ergebnis).</summary>
    public static async Task<IReadOnlyDictionary<Guid, WmsItemSummary>> FindAsync(
        IWmsItemReader reader,
        IEnumerable<Guid> itemIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(itemIds);
        var ids = itemIds.Where(id => id != Guid.Empty).Distinct().ToList();
        var result = new Dictionary<Guid, WmsItemSummary>();
        foreach (var chunk in ids.Chunk(ChunkSize))
        {
            var found = await reader.GetManyAsync(chunk, WmsDeskLimits.Language, cancellationToken).ConfigureAwait(false);
            foreach (var item in found)
            {
                result.TryAdd(item.ItemId, item);
            }
        }

        return result;
    }

    /// <summary>Bezeichnung des Kundenartikels in Meldungen: Nummer und Name.</summary>
    public static string Label(WmsItemSummary item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var text = $"{item.Number} {item.Name}".Trim();
        return text.Length == 0 ? "Der Artikel" : $"Artikel {text}";
    }
}
