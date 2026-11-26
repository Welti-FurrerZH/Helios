using Helios.Modules.Item.Application.Categories;
using Helios.Modules.Item.Domain.Categories;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Item.Tests.Categories;

/// <summary>Angemeldeter Benutzer mit genau den angegebenen Berechtigungen.</summary>
internal sealed class FakeCurrentUser : ICurrentUser
{
    private readonly HashSet<string> _permissions;

    public FakeCurrentUser(params string[] permissions)
    {
        _permissions = new HashSet<string>(permissions, StringComparer.Ordinal);
    }

    public UserId? Id => null;

    public string? UserName => "anna";

    public TenantId? TenantId => null;

    public bool IsAuthenticated => true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);

    /// <summary>Benutzer mit Lese-, Änderungs- und Löschrecht auf die Maske «Artikelkategorie».</summary>
    public static FakeCurrentUser Editor() =>
        new(ItemCategoryPermissions.View, ItemCategoryPermissions.Edit, ItemCategoryPermissions.Delete);

    /// <summary>Benutzer, der die Maske nur lesen darf.</summary>
    public static FakeCurrentUser Reader() => new(ItemCategoryPermissions.View);
}

/// <summary>Repository im Arbeitsspeicher. Es zählt, was die Handler damit tun.</summary>
internal sealed class InMemoryItemCategoryRepository : IItemCategoryRepository
{
    /// <summary>Anzahl Verweise je Eintrag, vom Test gesetzt.</summary>
    public Dictionary<ItemCategoryId, int> UseCounts { get; } = [];

    public Task<int> CountItemsAsync(ItemCategoryId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(UseCounts.GetValueOrDefault(id));

    private readonly List<ItemCategory> _items = [];

    public IReadOnlyList<ItemCategory> All => _items;

    public List<ItemCategory> Removed { get; } = [];

    public int Updates { get; private set; }

    public Task<ItemCategory?> GetByIdAsync(ItemCategoryId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(category => category.Id == id));

    public Task AddAsync(ItemCategory entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(ItemCategory entity) => Updates++;

    public void Remove(ItemCategory entity)
    {
        _items.Remove(entity);
        Removed.Add(entity);
    }

    public Task<bool> ExistsAsync(ItemCategoryId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(category => category.Id == id));

    public Task<IReadOnlyList<ItemCategory>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ItemCategory>>(_items.ToList());
}
