using Helios.Modules.Item.Application.Items;
using Helios.Modules.Item.Domain.Categories;
using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Domain.Items;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Item.Tests.Items;

/// <summary>Benutzer mit genau den angegebenen Berechtigungen; angemeldet, ausser bei <see cref="Anonymous"/>.</summary>
internal sealed class ItemTestUser : ICurrentUser
{
    private readonly HashSet<string> _permissions;

    public ItemTestUser(params string[] permissions)
    {
        _permissions = new HashSet<string>(permissions, StringComparer.Ordinal);
    }

    public UserId? Id => null;

    public string? UserName => IsAuthenticated ? "anna" : null;

    public TenantId? TenantId => null;

    public bool IsAuthenticated { get; private init; } = true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);

    /// <summary>Benutzer mit Lese-, Änderungs- und Löschrecht auf die Maske «Artikel».</summary>
    public static ItemTestUser Editor() =>
        new(ItemPermissions.View, ItemPermissions.Edit, ItemPermissions.Delete);

    /// <summary>Benutzer, der die Maske nur lesen darf.</summary>
    public static ItemTestUser Reader() => new(ItemPermissions.View);

    /// <summary>Angemeldeter Benutzer ohne ein Recht auf die Maske «Artikel».</summary>
    public static ItemTestUser WithoutRights() => new();

    /// <summary>Niemand ist angemeldet.</summary>
    public static ItemTestUser Anonymous() => new() { IsAuthenticated = false };
}

/// <summary>Artikelgruppen im Arbeitsspeicher, nur so weit die Artikel sie brauchen.</summary>
internal sealed class ItemTestGroups : IItemGroupRepository
{
    /// <summary>Anzahl Verweise je Eintrag, vom Test gesetzt.</summary>
    public Dictionary<ItemGroupId, int> UseCounts { get; } = [];

    public Task<int> CountItemsAsync(ItemGroupId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(UseCounts.GetValueOrDefault(id));

    private readonly List<ItemGroup> _items = [];

    public ItemGroup Add(int typeNumber, string name, bool isWarehouseRent = false)
    {
        var group = ItemGroup.Create(ItemGroupId.New(), typeNumber, string.Empty, name, 0, false, false, isWarehouseRent);
        _items.Add(group);
        return group;
    }

    public IReadOnlyList<ItemGroup> All => _items;

    public Task<ItemGroup?> GetByIdAsync(ItemGroupId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(group => group.Id == id));

    public Task AddAsync(ItemGroup entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(ItemGroup entity)
    {
    }

    public void Remove(ItemGroup entity) => _items.Remove(entity);

    public Task<bool> ExistsAsync(ItemGroupId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(group => group.Id == id));

    public Task<IReadOnlyList<ItemGroup>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ItemGroup>>(_items.ToList());
}

/// <summary>Artikelkategorien im Arbeitsspeicher, nur so weit die Artikel sie brauchen.</summary>
internal sealed class ItemTestCategories : IItemCategoryRepository
{
    /// <summary>Anzahl Verweise je Eintrag, vom Test gesetzt.</summary>
    public Dictionary<ItemCategoryId, int> UseCounts { get; } = [];

    public Task<int> CountItemsAsync(ItemCategoryId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(UseCounts.GetValueOrDefault(id));

    private readonly List<ItemCategory> _items = [];

    public void Seed(ItemCategory category) => _items.Add(category);

    public Task<ItemCategory?> GetByIdAsync(ItemCategoryId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(category => category.Id == id));

    public Task AddAsync(ItemCategory entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(ItemCategory entity)
    {
    }

    public void Remove(ItemCategory entity) => _items.Remove(entity);

    public Task<bool> ExistsAsync(ItemCategoryId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(category => category.Id == id));

    public Task<IReadOnlyList<ItemCategory>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ItemCategory>>(_items.ToList());
}

/// <summary>
/// Repository im Arbeitsspeicher. Es zählt, was die Handler damit tun, und sucht nach
/// denselben Regeln wie das Repository der Datenbank.
/// </summary>
internal sealed class InMemoryItemRepository(ItemTestGroups groups) : IItemRepository
{
    private readonly List<ItemDefinition> _items = [];

    public IReadOnlyList<ItemDefinition> All => _items;

    public List<ItemDefinition> Removed { get; } = [];

    public int Updates { get; private set; }

    /// <summary>Die Einschränkungen der letzten Suche, wie der Handler sie übergeben hat.</summary>
    public ItemSearchCriteria? LastCriteria { get; private set; }

    /// <summary>
    /// Anzahl der nicht gelöschten Preise je Artikel, wie die Maske «Artikelpreise» sie führt.
    /// Ein Artikel ohne Eintrag hat keine Preise.
    /// </summary>
    public Dictionary<ItemId, int> PriceCounts { get; } = [];

    public Task<int> CountPricesAsync(ItemId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(PriceCounts.GetValueOrDefault(id));

    public Task<ItemDefinition?> GetByIdAsync(ItemId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(item => item.Id == id));

    public Task AddAsync(ItemDefinition entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(ItemDefinition entity) => Updates++;

    public void Remove(ItemDefinition entity)
    {
        _items.Remove(entity);
        Removed.Add(entity);
    }

    public Task<bool> ExistsAsync(ItemId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(item => item.Id == id));

    public Task<ItemSearchResult> SearchAsync(ItemSearchCriteria criteria, CancellationToken cancellationToken = default)
    {
        LastCriteria = criteria;

        var text = (criteria.Text ?? string.Empty).Trim();

        var matches = _items
            .Where(item => criteria.IsActive is null || item.IsActive == criteria.IsActive)
            .Where(item => criteria.GroupId is null || item.GroupId == criteria.GroupId)
            .Where(item => criteria.CategoryId is null || item.CategoryId == criteria.CategoryId)
            .Where(item => criteria.GroupTypeNumber is null
                || groups.All.Any(group => group.TypeNumber == criteria.GroupTypeNumber && item.GroupId == group.Id))
            .Where(item => !criteria.ExcludeHelperItems || item.Number4.Length == 0)
            .Where(item => text.Length == 0
                || new[]
                    {
                        item.Name, item.NameFr, item.NameIt, item.NameEn,
                        item.Number, item.Number1, item.Number2, item.Number3, item.Number4,
                    }
                    .Any(value => value.Contains(text, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(item => item.Number, StringComparer.Ordinal)
            .ThenBy(item => item.Name, StringComparer.Ordinal)
            .ThenBy(item => item.Id.Value)
            .ToList();

        IReadOnlyList<ItemDefinition> page = matches.Skip(criteria.Skip).Take(criteria.Take).ToList();
        return Task.FromResult(new ItemSearchResult(page, matches.Count));
    }
}
