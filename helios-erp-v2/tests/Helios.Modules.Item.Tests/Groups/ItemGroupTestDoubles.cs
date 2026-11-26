using Helios.Modules.Item.Application.Groups;
using Helios.Modules.Item.Domain.Groups;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Item.Tests.Groups;

/// <summary>Benutzer mit genau den angegebenen Berechtigungen; angemeldet, ausser bei <see cref="Anonymous"/>.</summary>
internal sealed class FakeCurrentUser : ICurrentUser
{
    private readonly HashSet<string> _permissions;

    public FakeCurrentUser(params string[] permissions)
    {
        _permissions = new HashSet<string>(permissions, StringComparer.Ordinal);
    }

    public UserId? Id => null;

    public string? UserName => IsAuthenticated ? "anna" : null;

    public TenantId? TenantId => null;

    public bool IsAuthenticated { get; private init; } = true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);

    /// <summary>Benutzer mit Lese-, Änderungs- und Löschrecht auf die Maske «Artikelgruppe».</summary>
    public static FakeCurrentUser Editor() =>
        new(ItemGroupPermissions.View, ItemGroupPermissions.Edit, ItemGroupPermissions.Delete);

    /// <summary>Benutzer, der die Maske nur lesen darf.</summary>
    public static FakeCurrentUser Reader() => new(ItemGroupPermissions.View);

    /// <summary>Niemand ist angemeldet.</summary>
    public static FakeCurrentUser Anonymous() => new() { IsAuthenticated = false };
}

/// <summary>Repository im Arbeitsspeicher. Es zählt, was die Handler damit tun.</summary>
internal sealed class InMemoryItemGroupRepository : IItemGroupRepository
{
    /// <summary>Anzahl Verweise je Eintrag, vom Test gesetzt.</summary>
    public Dictionary<ItemGroupId, int> UseCounts { get; } = [];

    public Task<int> CountItemsAsync(ItemGroupId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(UseCounts.GetValueOrDefault(id));

    private readonly List<ItemGroup> _items = [];

    public IReadOnlyList<ItemGroup> All => _items;

    public List<ItemGroup> Removed { get; } = [];

    public int Updates { get; private set; }

    public Task<ItemGroup?> GetByIdAsync(ItemGroupId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(group => group.Id == id));

    public Task AddAsync(ItemGroup entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(ItemGroup entity) => Updates++;

    public void Remove(ItemGroup entity)
    {
        _items.Remove(entity);
        Removed.Add(entity);
    }

    public Task<bool> ExistsAsync(ItemGroupId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(group => group.Id == id));

    public Task<IReadOnlyList<ItemGroup>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ItemGroup>>(_items.ToList());
}
