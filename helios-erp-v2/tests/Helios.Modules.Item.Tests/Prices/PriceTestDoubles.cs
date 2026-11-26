using Helios.Modules.Item.Application.Prices;
using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Domain.Prices;
using Helios.Modules.Item.Tests.Items;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Item.Tests.Prices;

/// <summary>Benutzer mit genau den angegebenen Berechtigungen; angemeldet, ausser bei <see cref="Anonymous"/>.</summary>
internal sealed class PriceTestUser : ICurrentUser
{
    private readonly HashSet<string> _permissions;

    public PriceTestUser(params string[] permissions)
    {
        _permissions = new HashSet<string>(permissions, StringComparer.Ordinal);
    }

    public UserId? Id => null;

    public string? UserName => IsAuthenticated ? "anna" : null;

    public TenantId? TenantId => null;

    public bool IsAuthenticated { get; private init; } = true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);

    /// <summary>Benutzer mit Lese-, Änderungs- und Löschrecht auf die Maske «Artikelpreise».</summary>
    public static PriceTestUser Editor() =>
        new(ItemPricePermissions.View, ItemPricePermissions.Edit, ItemPricePermissions.Delete);

    /// <summary>Benutzer, der die Maske nur lesen darf.</summary>
    public static PriceTestUser Reader() => new(ItemPricePermissions.View);

    /// <summary>Angemeldeter Benutzer ohne ein Recht auf die Maske «Artikelpreise».</summary>
    public static PriceTestUser WithoutRights() => new();

    /// <summary>Niemand ist angemeldet.</summary>
    public static PriceTestUser Anonymous() => new() { IsAuthenticated = false };
}

/// <summary>Preislisten im Arbeitsspeicher.</summary>
internal sealed class InMemoryPriceListRepository : IPriceListRepository
{
    private readonly List<PriceList> _items = [];

    public IReadOnlyList<PriceList> All => _items;

    public List<PriceList> Removed { get; } = [];

    public int Updates { get; private set; }

    public Task<PriceList?> GetByIdAsync(PriceListId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(list => list.Id == id));

    public Task AddAsync(PriceList entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(PriceList entity) => Updates++;

    public void Remove(PriceList entity)
    {
        _items.Remove(entity);
        Removed.Add(entity);
    }

    public Task<bool> ExistsAsync(PriceListId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(list => list.Id == id));

    public Task<IReadOnlyList<PriceList>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PriceList>>(_items.ToList());

    public Task<PriceList?> FindByLegacyIdAsync(int legacyId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(list => list.LegacyId == legacyId));
}

/// <summary>Perioden im Arbeitsspeicher.</summary>
internal sealed class InMemoryPriceListPeriodRepository : IPriceListPeriodRepository
{
    private readonly List<PriceListPeriod> _items = [];

    public IReadOnlyList<PriceListPeriod> All => _items;

    public List<PriceListPeriod> Removed { get; } = [];

    public int Updates { get; private set; }

    public Task<PriceListPeriod?> GetByIdAsync(PriceListPeriodId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(period => period.Id == id));

    public Task AddAsync(PriceListPeriod entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(PriceListPeriod entity) => Updates++;

    public void Remove(PriceListPeriod entity)
    {
        _items.Remove(entity);
        Removed.Add(entity);
    }

    public Task<bool> ExistsAsync(PriceListPeriodId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(period => period.Id == id));

    public Task<IReadOnlyList<PriceListPeriod>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PriceListPeriod>>(_items.ToList());

    public Task<IReadOnlyList<PriceListPeriod>> ListByPriceListAsync(PriceListId priceListId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PriceListPeriod>>(_items.Where(period => period.PriceListId == priceListId).ToList());
}

/// <summary>
/// Artikelpreise im Arbeitsspeicher. Sucht nach denselben Regeln wie das Repository der
/// Datenbank; die Angaben der Artikel stammen aus dem Artikel-Repository des Tests.
/// </summary>
internal sealed class InMemoryItemPriceRepository(InMemoryItemRepository items) : IItemPriceRepository
{
    private readonly List<ItemPrice> _items = [];

    public IReadOnlyList<ItemPrice> All => _items;

    public List<ItemPrice> Removed { get; } = [];

    public int Updates { get; private set; }

    /// <summary>Die Einschränkungen der letzten Suche, wie der Handler sie übergeben hat.</summary>
    public ItemPriceSearchCriteria? LastCriteria { get; private set; }

    public Task<ItemPrice?> GetByIdAsync(ItemPriceId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(price => price.Id == id));

    public Task AddAsync(ItemPrice entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public Task AddRangeAsync(IReadOnlyCollection<ItemPrice> entities, CancellationToken cancellationToken = default)
    {
        _items.AddRange(entities);
        return Task.CompletedTask;
    }

    public void Update(ItemPrice entity) => Updates++;

    public void Remove(ItemPrice entity)
    {
        _items.Remove(entity);
        Removed.Add(entity);
    }

    public Task<bool> ExistsAsync(ItemPriceId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(price => price.Id == id));

    public Task<ItemPriceSearchResult> SearchAsync(ItemPriceSearchCriteria criteria, CancellationToken cancellationToken = default)
    {
        LastCriteria = criteria;

        var text = (criteria.Text ?? string.Empty).Trim();

        var matches = _items
            .Where(price => price.PeriodId == criteria.PeriodId)
            .Select(price => new { Price = price, Item = items.All.FirstOrDefault(item => item.Id == price.ItemId) })
            .Where(row => row.Item is not null)
            .Select(row => new ItemPriceListing(row.Price, row.Item!.Number, row.Item.Name, row.Item.GroupId, row.Item.IsActive))
            .Where(row => text.Length == 0
                || row.ItemName.Contains(text, StringComparison.OrdinalIgnoreCase)
                || row.ItemNumber.Contains(text, StringComparison.OrdinalIgnoreCase))
            .OrderBy(row => row.ItemName, StringComparer.Ordinal)
            .ThenBy(row => row.ItemNumber, StringComparer.Ordinal)
            .ThenBy(row => row.Price.Id.Value)
            .ToList();

        IReadOnlyList<ItemPriceListing> page = matches.Skip(criteria.Skip).Take(criteria.Take).ToList();
        return Task.FromResult(new ItemPriceSearchResult(page, matches.Count));
    }

    public Task<IReadOnlyList<ItemPrice>> ListByPeriodAsync(
        PriceListPeriodId periodId,
        bool onlyActiveItems,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ItemPrice>>(_items
            .Where(price => price.PeriodId == periodId)
            .Where(price => !onlyActiveItems || items.All.Any(item => item.Id == price.ItemId && item.IsActive))
            .ToList());

    public Task<IReadOnlyList<ItemPrice>> ListByItemAsync(ItemId itemId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ItemPrice>>(_items.Where(price => price.ItemId == itemId).ToList());
}
