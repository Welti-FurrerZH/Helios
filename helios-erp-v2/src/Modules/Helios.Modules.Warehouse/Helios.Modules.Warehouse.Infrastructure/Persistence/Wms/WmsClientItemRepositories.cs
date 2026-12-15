using Helios.Modules.Warehouse.Domain.Wms;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms;

// Repositories der Lagerkunden und Kundenartikel (Entwurf «WMS-Kern» 8.3). Get/Find verfolgt, List ohne Verfolgung.
internal sealed class WmsClientRepository(WarehouseDbContext context) : IWmsClientRepository
{
    public Task<WmsClient?> GetAsync(WmsClientId id, CancellationToken cancellationToken) =>
        context.Set<WmsClient>()
            .Include(client => client.Branches)
            .FirstOrDefaultAsync(client => client.Id == id, cancellationToken);

    public async Task<IReadOnlyList<WmsClient>> GetManyAsync(IReadOnlyCollection<WmsClientId> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var result = new List<WmsClient>();
        foreach (var chunk in WmsModelBuilding.InChunks(ids))
        {
            result.AddRange(await context.Set<WmsClient>()
                .Include(client => client.Branches)
                .Where(client => chunk.Contains(client.Id))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false));
        }

        return result;
    }

    public Task<WmsClient?> FindByNumberAsync(int number, CancellationToken cancellationToken) =>
        context.Set<WmsClient>()
            .Include(client => client.Branches)
            .FirstOrDefaultAsync(client => client.Number == number, cancellationToken);

    public Task<WmsClient?> FindByLegacyIdAsync(int legacyId, CancellationToken cancellationToken) =>
        context.Set<WmsClient>()
            .IgnoreQueryFilters()
            .Include(client => client.Branches)
            .Where(client => client.TenantId == context.CurrentTenantId)
            .FirstOrDefaultAsync(client => client.LegacyId == legacyId, cancellationToken);

    public Task<bool> NumberExistsAsync(int number, WmsClientId? except, CancellationToken cancellationToken)
    {
        var query = context.Set<WmsClient>().Where(client => client.Number == number);
        if (except is { } other)
        {
            query = query.Where(client => client.Id != other);
        }

        return query.AnyAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<WmsClient>> ListAsync(bool onlyActive, int take, CancellationToken cancellationToken)
    {
        var query = context.Set<WmsClient>().AsNoTracking();
        if (onlyActive)
        {
            query = query.Where(client => client.IsActive);
        }

        return await query
            .OrderBy(client => client.Number)
            .Take(WmsModelBuilding.Take(take))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public void Add(WmsClient client) => context.Set<WmsClient>().Add(client);

    public void Update(WmsClient client) => WmsModelBuilding.EnsureTracked(context, client);

    public void Remove(WmsClient client) => context.Set<WmsClient>().Remove(client);
}

internal sealed class WmsItemRepository(WarehouseDbContext context) : IWmsItemRepository
{
    public Task<WmsItem?> GetAsync(WmsItemId id, CancellationToken cancellationToken) =>
        context.Set<WmsItem>().FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

    public async Task<IReadOnlyList<WmsItem>> GetManyAsync(IReadOnlyCollection<WmsItemId> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var result = new List<WmsItem>();
        foreach (var chunk in WmsModelBuilding.InChunks(ids))
        {
            result.AddRange(await context.Set<WmsItem>()
                .Where(item => chunk.Contains(item.Id))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false));
        }

        return result;
    }

    public Task<WmsItem?> FindByNumberAsync(WmsClientId clientId, string number, CancellationToken cancellationToken)
    {
        var text = WmsValues.Clean(number);
        return context.Set<WmsItem>()
            .Where(item => item.ClientId == clientId && item.Number == text)
            .OrderBy(item => item.CreatedAt)
            .ThenBy(item => item.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task<bool> NumberExistsAsync(WmsClientId clientId, string number, WmsItemId? except, CancellationToken cancellationToken)
    {
        var text = WmsValues.Clean(number);
        var query = context.Set<WmsItem>().Where(item => item.ClientId == clientId && item.Number == text);
        if (except is { } other)
        {
            query = query.Where(item => item.Id != other);
        }

        return query.AnyAsync(cancellationToken);
    }

    public Task<WmsItem?> FindByLegacyIdAsync(int legacyId, CancellationToken cancellationToken) =>
        context.Set<WmsItem>()
            .IgnoreQueryFilters()
            .Where(item => item.TenantId == context.CurrentTenantId)
            .FirstOrDefaultAsync(item => item.LegacyId == legacyId, cancellationToken);

    public async Task<bool> AnyInGroupAsync(WmsItemGroupId groupId, CancellationToken cancellationToken)
    {
        // Über den Index (tenant_id, client_id, group_id): erst der Lagerkunde der Gruppe.
        var clientId = await context.Set<WmsItemGroup>()
            .IgnoreQueryFilters()
            .Where(group => group.TenantId == context.CurrentTenantId && group.Id == groupId)
            .Select(group => (WmsClientId?)group.ClientId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        return clientId is { } client
            && await context.Set<WmsItem>()
                .AnyAsync(item => item.ClientId == client && item.GroupId == groupId, cancellationToken)
                .ConfigureAwait(false);
    }

    public async Task<bool> AnyInCategoryAsync(WmsItemCategoryId categoryId, CancellationToken cancellationToken)
    {
        var clientId = await context.Set<WmsItemCategory>()
            .IgnoreQueryFilters()
            .Where(category => category.TenantId == context.CurrentTenantId && category.Id == categoryId)
            .Select(category => (WmsClientId?)category.ClientId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        return clientId is { } client
            && await context.Set<WmsItem>()
                .AnyAsync(item => item.ClientId == client && item.CategoryId == categoryId, cancellationToken)
                .ConfigureAwait(false);
    }

    public void Add(WmsItem item) => context.Set<WmsItem>().Add(item);

    public void Update(WmsItem item) => WmsModelBuilding.EnsureTracked(context, item);

    public void Remove(WmsItem item) => context.Set<WmsItem>().Remove(item);

    public Task<WmsItemGroup?> GetGroupAsync(WmsItemGroupId id, CancellationToken cancellationToken) =>
        context.Set<WmsItemGroup>().FirstOrDefaultAsync(group => group.Id == id, cancellationToken);

    public async Task<IReadOnlyList<WmsItemGroup>> ListGroupsAsync(WmsClientId clientId, CancellationToken cancellationToken) =>
        await context.Set<WmsItemGroup>()
            .AsNoTracking()
            .Where(group => group.ClientId == clientId)
            .OrderBy(group => group.SortOrder)
            .ThenBy(group => group.Name)
            .Take(WmsModelBuilding.MaxTake)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public void AddGroup(WmsItemGroup group) => context.Set<WmsItemGroup>().Add(group);

    public void RemoveGroup(WmsItemGroup group) => context.Set<WmsItemGroup>().Remove(group);

    public Task<WmsItemCategory?> GetCategoryAsync(WmsItemCategoryId id, CancellationToken cancellationToken) =>
        context.Set<WmsItemCategory>().FirstOrDefaultAsync(category => category.Id == id, cancellationToken);

    public async Task<IReadOnlyList<WmsItemCategory>> ListCategoriesAsync(WmsClientId clientId, CancellationToken cancellationToken) =>
        await context.Set<WmsItemCategory>()
            .AsNoTracking()
            .Where(category => category.ClientId == clientId)
            .OrderBy(category => category.Name)
            .Take(WmsModelBuilding.MaxTake)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public void AddCategory(WmsItemCategory category) => context.Set<WmsItemCategory>().Add(category);

    public void RemoveCategory(WmsItemCategory category) => context.Set<WmsItemCategory>().Remove(category);

    public Task<WmsManufacturer?> GetManufacturerAsync(WmsManufacturerId id, CancellationToken cancellationToken) =>
        context.Set<WmsManufacturer>().FirstOrDefaultAsync(manufacturer => manufacturer.Id == id, cancellationToken);

    public async Task<IReadOnlyList<WmsManufacturer>> ListManufacturersAsync(WmsClientId clientId, CancellationToken cancellationToken) =>
        await context.Set<WmsManufacturer>()
            .AsNoTracking()
            .Where(manufacturer => manufacturer.ClientId == clientId)
            .OrderBy(manufacturer => manufacturer.Company)
            .ThenBy(manufacturer => manufacturer.Name)
            .Take(WmsModelBuilding.MaxTake)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public void AddManufacturer(WmsManufacturer manufacturer) => context.Set<WmsManufacturer>().Add(manufacturer);

    public void RemoveManufacturer(WmsManufacturer manufacturer) => context.Set<WmsManufacturer>().Remove(manufacturer);

    public Task<WmsItemPicture?> GetPictureAsync(WmsItemPictureId id, CancellationToken cancellationToken) =>
        context.Set<WmsItemPicture>().FirstOrDefaultAsync(picture => picture.Id == id, cancellationToken);

    public async Task<IReadOnlyList<WmsItemPicture>> ListPicturesAsync(WmsItemId itemId, CancellationToken cancellationToken) =>
        await context.Set<WmsItemPicture>()
            .AsNoTracking()
            .Where(picture => picture.ItemId == itemId)
            .OrderBy(picture => picture.SortOrder)
            .ThenBy(picture => picture.CreatedAt)
            .Take(WmsModelBuilding.MaxTake)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public void AddPicture(WmsItemPicture picture) => context.Set<WmsItemPicture>().Add(picture);

    public void RemovePicture(WmsItemPicture picture) => context.Set<WmsItemPicture>().Remove(picture);
}
