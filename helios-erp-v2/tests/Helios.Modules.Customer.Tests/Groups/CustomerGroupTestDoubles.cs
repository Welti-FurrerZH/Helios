using Helios.Modules.Customer.Application.Groups;
using Helios.Modules.Customer.Domain.Groups;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Customer.Tests.Groups;

/// <summary>Benutzer mit genau den angegebenen Berechtigungen; angemeldet oder nicht.</summary>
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

    public bool IsAuthenticated { get; init; } = true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);

    /// <summary>Benutzer mit Lese-, Änderungs- und Löschrecht auf die Maske «Kundengruppe».</summary>
    public static FakeCurrentUser Editor() =>
        new(CustomerGroupPermissions.View, CustomerGroupPermissions.Edit, CustomerGroupPermissions.Delete);

    /// <summary>Benutzer, der die Maske nur lesen darf.</summary>
    public static FakeCurrentUser Reader() => new(CustomerGroupPermissions.View);

    /// <summary>Niemand ist angemeldet.</summary>
    public static FakeCurrentUser Anonymous() => new() { IsAuthenticated = false };
}

/// <summary>Repository im Arbeitsspeicher. Es zählt, was die Handler damit tun.</summary>
internal sealed class InMemoryCustomerGroupRepository : ICustomerGroupRepository
{
    private readonly List<CustomerGroup> _items = [];

    /// <summary>Anzahl Verweise je Eintrag, vom Test gesetzt.</summary>
    public Dictionary<CustomerGroupId, int> UseCounts { get; } = [];

    public Task<int> CountCustomersAsync(CustomerGroupId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(UseCounts.GetValueOrDefault(id));

    public IReadOnlyList<CustomerGroup> All => _items;

    public List<CustomerGroup> Removed { get; } = [];

    public int Updates { get; private set; }

    public Task<CustomerGroup?> GetByIdAsync(CustomerGroupId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(group => group.Id == id));

    public Task AddAsync(CustomerGroup entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(CustomerGroup entity) => Updates++;

    public void Remove(CustomerGroup entity)
    {
        _items.Remove(entity);
        Removed.Add(entity);
    }

    public Task<bool> ExistsAsync(CustomerGroupId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(group => group.Id == id));

    public Task<IReadOnlyList<CustomerGroup>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<CustomerGroup>>(_items.ToList());
}
