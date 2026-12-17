using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Items;

/// <summary>
/// Lesesicht der Kundenartikel (Paket WS). Ohne Verfolgung, je Lagerkunde über <c>wms_items (tenant_id, client_id,
/// number)</c> bzw. <c>(tenant_id, client_id, group_id)</c>, geblättert. Filter und Sortierung nach Verfügbarkeit
/// (Teil 4 WR-P30, WR-P31) brauchen Bestand und Reservierung aller Treffer: dann liest die Suche die Ids der Treffer
/// (höchstens <see cref="MaxAvailabilityCandidates"/>), die Zahlen in Blöcken und blättert im Speicher.
/// Die Textsuche wirkt in Nummern und deutscher Bezeichnung des Lagerkunden; die Übersetzungen liegen in <c>jsonb</c>
/// und werden nicht durchsucht.
/// </summary>
internal sealed class WmsItemReadStore(WarehouseDbContext context) : IWmsItemReadStore
{
    /// <summary>Höchstens so viele Treffer sortiert bzw. filtert die Suche nach Verfügbarkeit.</summary>
    public const int MaxAvailabilityCandidates = 20_000;

    /// <summary>Höchstens so viele Kundenartikel trägt eine Seriennummer (übernommene Doppel).</summary>
    private const int MaxSerialItems = 50;

    public async Task<WmsItemIdPage> SearchAsync(WmsItemQuery query, int skip, int take, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        WmsItemId[]? serialItems = null;
        if (!string.IsNullOrWhiteSpace(query.SerialNumber))
        {
            var ids = await SerialItemsQuery(context.Set<SerialNumber>(), query.SerialNumber.Trim()).ToListAsync(ct).ConfigureAwait(false);
            if (ids.Count == 0)
            {
                return new WmsItemIdPage([], 0);
            }

            serialItems = [.. ids.Select(WmsItemId.From)];
        }

        var filtered = FilterQuery(context.Set<WmsItem>(), query, serialItems);
        if (query.Availability == WmsAvailabilityFilter.None && query.Sort != WmsItemSort.Available)
        {
            var total = await filtered.CountAsync(ct).ConfigureAwait(false);
            if (total == 0)
            {
                return new WmsItemIdPage([], 0);
            }

            var page = await SortQuery(filtered, context.Set<WmsItemGroup>(), query.Sort, query.Descending)
                .Skip(Math.Max(0, skip))
                .Take(Math.Max(1, take))
                .Select(item => item.Id)
                .ToListAsync(ct)
                .ConfigureAwait(false);
            return new WmsItemIdPage([.. page.Select(id => id.Value)], total);
        }

        var candidates = await SortQuery(filtered, context.Set<WmsItemGroup>(), WmsItemSort.Number, descending: false)
            .Select(item => item.Id)
            .Take(MaxAvailabilityCandidates + 1)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        EnsureAvailabilityCandidates(candidates.Count);

        var ordered = candidates.Select(id => id.Value).ToList();
        var stock = await StockAsync(ordered, ct).ConfigureAwait(false);
        var list = ByAvailability(ordered, stock, query);
        if (query.Sort != WmsItemSort.Available && (query.Sort != WmsItemSort.Number || query.Descending))
        {
            // Sortierung nach Name oder Gruppe bzw. absteigend: über die Datenbank nur für die gefilterten Ids.
            var sorted = await SortedIdsAsync(filtered, query, [.. list], ct).ConfigureAwait(false);
            return new WmsItemIdPage([.. sorted.Skip(Math.Max(0, skip)).Take(Math.Max(1, take))], sorted.Count);
        }

        return new WmsItemIdPage([.. list.Skip(Math.Max(0, skip)).Take(Math.Max(1, take))], list.Count);
    }

    /// <summary>
    /// Filter und Sortierung nach Verfügbarkeit im Speicher (WR-62, Teil 4 WR-P30, WR-P31): «verfügbar» = Bestand −
    /// reserviert &gt; 0, «reserviert» = Bestand &gt; 0 und reserviert &gt; 0; bei gleicher Verfügbarkeit bleibt die
    /// Reihenfolge nach Artikelnummer. Fehlende Zahlen gelten als 0.
    /// </summary>
    internal static List<Guid> ByAvailability(IReadOnlyList<Guid> orderedByNumber, IReadOnlyDictionary<Guid, WmsItemStock> stock, WmsItemQuery query)
    {
        var figures = orderedByNumber.Select((id, index) => (Id: id, Index: index, Stock: stock.GetValueOrDefault(id)));
        var matches = query.Availability switch
        {
            WmsAvailabilityFilter.Available => figures.Where(row => row.Stock.Available > 0m),
            WmsAvailabilityFilter.Reserved => figures.Where(row => row.Stock.InStock > 0m && row.Stock.Reserved > 0m),
            _ => figures,
        };
        if (query.Sort == WmsItemSort.Available)
        {
            matches = query.Descending
                ? matches.OrderByDescending(row => row.Stock.Available).ThenBy(row => row.Index)
                : matches.OrderBy(row => row.Stock.Available).ThenBy(row => row.Index);
        }

        return [.. matches.Select(row => row.Id)];
    }

    /// <summary>
    /// Zu viele Treffer für Filter oder Sortierung nach Verfügbarkeit: Regelmeldung (HTTP 422 über die Behandlung der
    /// Domänen-Ausnahmen) statt eines Serverfehlers; die Suche kürzt nicht still.
    /// </summary>
    internal static void EnsureAvailabilityCandidates(int count)
    {
        if (count > MaxAvailabilityCandidates)
        {
            throw new BusinessRuleViolationException(
                WmsItemRuleNames.TooManyCandidates,
                $"Mehr als {MaxAvailabilityCandidates} Kundenartikel für Filter oder Sortierung nach Verfügbarkeit; bitte Filter einschränken.");
        }
    }

    public async Task<IReadOnlyList<WmsItem>> ListByIdsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        var result = new List<WmsItem>();
        foreach (var chunk in itemIds.Where(id => id != Guid.Empty).Distinct().Chunk(WmsItemLimits.Chunk))
        {
            var ids = chunk.Select(WmsItemId.From).ToArray();
            result.AddRange(await ByIdsQuery(context.Set<WmsItem>(), ids).ToListAsync(ct).ConfigureAwait(false));
        }

        return result;
    }

    public async Task<IReadOnlyDictionary<Guid, WmsItemStock>> StockAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken ct)
    {
        var figures = await new WmsStockFigures(context).ForItemsAsync(itemIds, ct).ConfigureAwait(false);
        return figures.ToDictionary(pair => pair.Key, pair => new WmsItemStock(pair.Value.InStock, pair.Value.Reserved));
    }

    public async Task<bool> HasSerialsOrStockAsync(Guid itemId, CancellationToken ct) =>
        await context.Set<SerialNumber>().AsNoTracking().AnyAsync(serial => serial.ItemId == itemId, ct).ConfigureAwait(false)
        || await HasStockAsync(itemId, ct).ConfigureAwait(false);

    public Task<bool> HasStockAsync(Guid itemId, CancellationToken ct) =>
        new WmsStockFigures(context).AnyStockAsync([itemId], ct);

    public Task<bool> HasStoredSerialsAsync(Guid itemId, CancellationToken ct) =>
        StoredSerialsQuery(context.Set<SerialNumber>(), itemId).AnyAsync(ct);

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<WmsItemPicture>>> PicturesAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        var result = new Dictionary<Guid, IReadOnlyList<WmsItemPicture>>();
        foreach (var chunk in itemIds.Where(id => id != Guid.Empty).Distinct().Chunk(WmsItemLimits.Chunk))
        {
            var ids = chunk.Select(WmsItemId.From).ToArray();
            var pictures = await PicturesQuery(context.Set<WmsItemPicture>(), ids).ToListAsync(ct).ConfigureAwait(false);
            foreach (var group in pictures.GroupBy(picture => picture.ItemId.Value))
            {
                result[group.Key] = [.. group.Take(WmsItemLimits.MaxPictures)];
            }
        }

        return result;
    }

    public Task<WmsItemPicture?> FindPictureAsync(Guid pictureId, CancellationToken ct)
    {
        var id = WmsItemPictureId.From(pictureId);
        return context.Set<WmsItemPicture>().AsNoTracking().FirstOrDefaultAsync(picture => picture.Id == id, ct);
    }

    public async Task<IReadOnlyList<WmsItemGroup>> ListGroupsAsync(Guid clientId, string? search, int maxRows, CancellationToken ct) =>
        await GroupsQuery(context.Set<WmsItemGroup>(), WmsClientId.From(clientId), search, maxRows).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<WmsItemCategory>> ListCategoriesAsync(Guid clientId, string? search, int maxRows, CancellationToken ct) =>
        await CategoriesQuery(context.Set<WmsItemCategory>(), WmsClientId.From(clientId), search, maxRows).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<WmsManufacturer>> ListManufacturersAsync(Guid clientId, string? company, int maxRows, CancellationToken ct) =>
        await ManufacturersQuery(context.Set<WmsManufacturer>(), WmsClientId.From(clientId), company, maxRows).ToListAsync(ct).ConfigureAwait(false);

    public async Task<WmsItemMasterDataSet> MasterDataAsync(
        IReadOnlyCollection<Guid> groupIds,
        IReadOnlyCollection<Guid> categoryIds,
        IReadOnlyCollection<Guid> manufacturerIds,
        CancellationToken ct)
    {
        var groups = new Dictionary<Guid, WmsItemGroup>();
        foreach (var chunk in Clean(groupIds).Chunk(WmsItemLimits.Chunk))
        {
            var ids = chunk.Select(WmsItemGroupId.From).ToArray();
            foreach (var group in await context.Set<WmsItemGroup>().AsNoTracking().Where(row => ids.Contains(row.Id)).ToListAsync(ct).ConfigureAwait(false))
            {
                groups[group.Id.Value] = group;
            }
        }

        var categories = new Dictionary<Guid, WmsItemCategory>();
        foreach (var chunk in Clean(categoryIds).Chunk(WmsItemLimits.Chunk))
        {
            var ids = chunk.Select(WmsItemCategoryId.From).ToArray();
            foreach (var category in await context.Set<WmsItemCategory>().AsNoTracking().Where(row => ids.Contains(row.Id)).ToListAsync(ct).ConfigureAwait(false))
            {
                categories[category.Id.Value] = category;
            }
        }

        var manufacturers = new Dictionary<Guid, WmsManufacturer>();
        foreach (var chunk in Clean(manufacturerIds).Chunk(WmsItemLimits.Chunk))
        {
            var ids = chunk.Select(WmsManufacturerId.From).ToArray();
            foreach (var manufacturer in await context.Set<WmsManufacturer>().AsNoTracking().Where(row => ids.Contains(row.Id)).ToListAsync(ct).ConfigureAwait(false))
            {
                manufacturers[manufacturer.Id.Value] = manufacturer;
            }
        }

        return new WmsItemMasterDataSet(groups, categories, manufacturers);
    }

    public Task<bool> GroupNameInUseAsync(Guid clientId, int typeNumber, string name, Guid? exceptGroupId, CancellationToken ct)
    {
        var client = WmsClientId.From(clientId);
        var pattern = StorageLocationRepository.EscapeLike((name ?? string.Empty).Trim());
        var groups = context.Set<WmsItemGroup>().AsNoTracking()
            .Where(group => group.ClientId == client && group.TypeNumber == typeNumber && EF.Functions.ILike(group.Name, pattern, "\\"));
        if (exceptGroupId is { } except)
        {
            var id = WmsItemGroupId.From(except);
            groups = groups.Where(group => group.Id != id);
        }

        return groups.AnyAsync(ct);
    }

    public Task<bool> CategoryNameInUseAsync(Guid clientId, string name, Guid? exceptCategoryId, CancellationToken ct)
    {
        var client = WmsClientId.From(clientId);
        var pattern = StorageLocationRepository.EscapeLike((name ?? string.Empty).Trim());
        var categories = context.Set<WmsItemCategory>().AsNoTracking()
            .Where(category => category.ClientId == client && EF.Functions.ILike(category.Name, pattern, "\\"));
        if (exceptCategoryId is { } except)
        {
            var id = WmsItemCategoryId.From(except);
            categories = categories.Where(category => category.Id != id);
        }

        return categories.AnyAsync(ct);
    }

    public Task<bool> IsReferencedAsync(Guid clientId, WmsMasterDataKind kind, Guid id, CancellationToken ct) =>
        ReferenceQuery(context.Set<WmsItem>(), WmsClientId.From(clientId), kind, id).AnyAsync(ct);

    public Task<bool> CategoryHasPricesAsync(Guid clientId, Guid categoryId, CancellationToken ct) =>
        CategoryPricesQuery(context.Set<WmsPriceModel>(), context.Set<WmsPrice>(), WmsClientId.From(clientId), WmsItemCategoryId.From(categoryId)).AnyAsync(ct);

    public Task<string?> ClientNameAsync(Guid clientId, CancellationToken ct)
    {
        var id = WmsClientId.From(clientId);
        return context.Set<WmsClient>().AsNoTracking().Where(client => client.Id == id).Select(client => (string?)client.Name).FirstOrDefaultAsync(ct);
    }

    /// <summary>Filter der Suche; immer je Lagerkunde.</summary>
    internal static IQueryable<WmsItem> FilterQuery(IQueryable<WmsItem> items, WmsItemQuery query, WmsItemId[]? serialItems)
    {
        var client = WmsClientId.From(query.ClientId);
        var result = items.AsNoTracking().Where(item => item.ClientId == client);
        if (query.ItemId is { } itemId)
        {
            var id = WmsItemId.From(itemId);
            result = result.Where(item => item.Id == id);
        }

        if (serialItems is not null)
        {
            result = result.Where(item => serialItems.Contains(item.Id));
        }

        if (query.GroupId is { } groupId)
        {
            var group = (WmsItemGroupId?)WmsItemGroupId.From(groupId);
            result = result.Where(item => item.GroupId == group);
        }

        if (query.CategoryId is { } categoryId)
        {
            var category = (WmsItemCategoryId?)WmsItemCategoryId.From(categoryId);
            result = result.Where(item => item.CategoryId == category);
        }

        if (query.ManufacturerId is { } manufacturerId)
        {
            var manufacturer = (WmsManufacturerId?)WmsManufacturerId.From(manufacturerId);
            result = result.Where(item => item.ManufacturerId == manufacturer);
        }

        if (query.OnlyActive)
        {
            result = result.Where(item => item.IsActive);
        }

        if (query.OnlySerialItems)
        {
            result = result.Where(item => item.HasSerialNumbers);
        }

        var prefix = (query.NumberPrefix ?? string.Empty).Trim();
        if (prefix.Length > 0)
        {
            var pattern = StorageLocationRepository.EscapeLike(prefix) + "%";
            result = result.Where(item => EF.Functions.ILike(item.Number, pattern, "\\"));
        }

        var term = (query.Search ?? string.Empty).Trim();
        if (term.Length > 0)
        {
            var pattern = "%" + StorageLocationRepository.EscapeLike(term) + "%";
            result = result.Where(item =>
                EF.Functions.ILike(item.Number, pattern, "\\")
                || EF.Functions.ILike(item.Number1, pattern, "\\")
                || EF.Functions.ILike(item.Number2, pattern, "\\")
                || EF.Functions.ILike(item.Number3, pattern, "\\")
                || EF.Functions.ILike(item.Number4, pattern, "\\")
                || EF.Functions.ILike(item.Name, pattern, "\\"));
        }

        return result;
    }

    /// <summary>Sortierung aus fester Liste (Teil 4 WR-P31); stabil über die Id. Gruppe nach ihrem Namen.</summary>
    internal static IQueryable<WmsItem> SortQuery(IQueryable<WmsItem> items, IQueryable<WmsItemGroup> groups, WmsItemSort sort, bool descending) =>
        (sort, descending) switch
        {
            (WmsItemSort.Name, false) => items.OrderBy(item => item.Name).ThenBy(item => item.Number).ThenBy(item => item.Id),
            (WmsItemSort.Name, true) => items.OrderByDescending(item => item.Name).ThenBy(item => item.Number).ThenBy(item => item.Id),
            (WmsItemSort.Group, false) => items
                .OrderBy(item => groups.Where(group => group.Id == item.GroupId).Select(group => group.Name).FirstOrDefault())
                .ThenBy(item => item.Number)
                .ThenBy(item => item.Id),
            (WmsItemSort.Group, true) => items
                .OrderByDescending(item => groups.Where(group => group.Id == item.GroupId).Select(group => group.Name).FirstOrDefault())
                .ThenBy(item => item.Number)
                .ThenBy(item => item.Id),
            (_, true) => items.OrderByDescending(item => item.Number).ThenBy(item => item.Id),
            _ => items.OrderBy(item => item.Number).ThenBy(item => item.Id),
        };

    /// <summary>Kundenartikel nach Id über den Primärschlüssel.</summary>
    internal static IQueryable<WmsItem> ByIdsQuery(IQueryable<WmsItem> items, WmsItemId[] ids) =>
        items.AsNoTracking().Where(item => ids.Contains(item.Id));

    /// <summary>
    /// Kundenartikel mit dieser Seriennummer (genau, Herkunft WMS; über <c>serial_numbers (tenant_id, origin, number)</c>).
    /// </summary>
    internal static IQueryable<Guid> SerialItemsQuery(IQueryable<SerialNumber> serials, string number) =>
        serials.AsNoTracking()
            .Where(serial => serial.Origin == DataOrigin.Wms && serial.Number == number)
            .Select(serial => serial.ItemId)
            .Distinct()
            .Take(MaxSerialItems);

    /// <summary>WR-14: Seriennummern im Zustand 1, 2 oder 7 (über <c>serial_numbers (tenant_id, item_id)</c>).</summary>
    internal static IQueryable<SerialNumber> StoredSerialsQuery(IQueryable<SerialNumber> serials, Guid itemId) =>
        serials.AsNoTracking().Where(serial =>
            serial.ItemId == itemId
            && (serial.State == SerialState.InStock || serial.State == SerialState.InStockReturned || serial.State == SerialState.InTransit));

    /// <summary>Bilder der Kundenartikel nach Reihenfolge.</summary>
    internal static IQueryable<WmsItemPicture> PicturesQuery(IQueryable<WmsItemPicture> pictures, WmsItemId[] itemIds) =>
        pictures.AsNoTracking()
            .Where(picture => itemIds.Contains(picture.ItemId))
            .OrderBy(picture => picture.ItemId)
            .ThenBy(picture => picture.SortOrder)
            .ThenBy(picture => picture.Id);

    /// <summary>Gruppen des Lagerkunden, begrenzt.</summary>
    internal static IQueryable<WmsItemGroup> GroupsQuery(IQueryable<WmsItemGroup> groups, WmsClientId clientId, string? search, int maxRows)
    {
        var query = groups.AsNoTracking().Where(group => group.ClientId == clientId);
        var term = (search ?? string.Empty).Trim();
        if (term.Length > 0)
        {
            var pattern = "%" + StorageLocationRepository.EscapeLike(term) + "%";
            query = query.Where(group => EF.Functions.ILike(group.Name, pattern, "\\") || EF.Functions.ILike(group.Number, pattern, "\\"));
        }

        return query.OrderBy(group => group.SortOrder).ThenBy(group => group.Name).ThenBy(group => group.Id).Take(Math.Max(1, maxRows));
    }

    /// <summary>Kategorien des Lagerkunden, begrenzt.</summary>
    internal static IQueryable<WmsItemCategory> CategoriesQuery(IQueryable<WmsItemCategory> categories, WmsClientId clientId, string? search, int maxRows)
    {
        var query = categories.AsNoTracking().Where(category => category.ClientId == clientId);
        var term = (search ?? string.Empty).Trim();
        if (term.Length > 0)
        {
            var pattern = "%" + StorageLocationRepository.EscapeLike(term) + "%";
            query = query.Where(category => EF.Functions.ILike(category.Name, pattern, "\\") || EF.Functions.ILike(category.Number, pattern, "\\"));
        }

        return query.OrderBy(category => category.Name).ThenBy(category => category.Id).Take(Math.Max(1, maxRows));
    }

    /// <summary>Hersteller des Lagerkunden, begrenzt.</summary>
    internal static IQueryable<WmsManufacturer> ManufacturersQuery(IQueryable<WmsManufacturer> manufacturers, WmsClientId clientId, string? company, int maxRows)
    {
        var query = manufacturers.AsNoTracking().Where(manufacturer => manufacturer.ClientId == clientId);
        var term = (company ?? string.Empty).Trim();
        if (term.Length > 0)
        {
            var pattern = "%" + StorageLocationRepository.EscapeLike(term) + "%";
            query = query.Where(manufacturer => EF.Functions.ILike(manufacturer.Company, pattern, "\\"));
        }

        return query.OrderBy(manufacturer => manufacturer.Company).ThenBy(manufacturer => manufacturer.Name).ThenBy(manufacturer => manufacturer.Id)
            .Take(Math.Max(1, maxRows));
    }

    /// <summary>
    /// Preise der Kategorie im Preismodell des Lagerkunden (über <c>wms_price_models (tenant_id, client_id)</c> und
    /// <c>wms_prices (model_id, category_id, …)</c>).
    /// </summary>
    internal static IQueryable<WmsPrice> CategoryPricesQuery(
        IQueryable<WmsPriceModel> models,
        IQueryable<WmsPrice> prices,
        WmsClientId clientId,
        WmsItemCategoryId categoryId)
    {
        var modelIds = models.Where(model => model.ClientId == clientId).Select(model => model.Id);
        return prices.AsNoTracking().Where(price => modelIds.Contains(price.ModelId) && price.CategoryId == categoryId);
    }

    /// <summary>Kundenartikel des Lagerkunden, die auf den Eintrag verweisen.</summary>
    internal static IQueryable<WmsItem> ReferenceQuery(IQueryable<WmsItem> items, WmsClientId clientId, WmsMasterDataKind kind, Guid id)
    {
        var query = items.AsNoTracking().Where(item => item.ClientId == clientId);
        return kind switch
        {
            WmsMasterDataKind.Group => query.Where(item => item.GroupId == (WmsItemGroupId?)WmsItemGroupId.From(id)),
            WmsMasterDataKind.Category => query.Where(item => item.CategoryId == (WmsItemCategoryId?)WmsItemCategoryId.From(id)),
            _ => query.Where(item => item.ManufacturerId == (WmsManufacturerId?)WmsManufacturerId.From(id)),
        };
    }

    private static IEnumerable<Guid> Clean(IEnumerable<Guid> ids) => ids.Where(id => id != Guid.Empty).Distinct();

    private async Task<List<Guid>> SortedIdsAsync(IQueryable<WmsItem> filtered, WmsItemQuery query, HashSet<Guid> keep, CancellationToken ct)
    {
        var ordered = await SortQuery(filtered, context.Set<WmsItemGroup>(), query.Sort, query.Descending)
            .Select(item => item.Id)
            .Take(MaxAvailabilityCandidates)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        return [.. ordered.Select(id => id.Value).Where(keep.Contains)];
    }
}
