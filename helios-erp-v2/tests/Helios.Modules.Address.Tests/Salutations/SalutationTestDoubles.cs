using Helios.Modules.Address.Application.Salutations;
using Helios.Modules.Address.Domain.Salutations;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Address.Tests.Salutations;

/// <summary>Angemeldeter oder anonymer Benutzer mit einer festen Liste von Rechten.</summary>
internal sealed class TestUser : ICurrentUser
{
    private TestUser(bool isAuthenticated, IReadOnlyCollection<string> permissions)
    {
        IsAuthenticated = isAuthenticated;
        Permissions = permissions;
    }

    public UserId? Id => null;

    public string? UserName => IsAuthenticated ? "anna" : null;

    public TenantId? TenantId => null;

    public bool IsAuthenticated { get; }

    public IReadOnlyCollection<string> Permissions { get; }

    public bool HasPermission(string permission) => Permissions.Contains(permission);

    public static TestUser With(params string[] permissions) => new(true, permissions);

    /// <summary>Darf die Maske lesen, ändern und löschen.</summary>
    public static TestUser Editor() =>
        With(SalutationPermissions.View, SalutationPermissions.Edit, SalutationPermissions.Delete);

    public static TestUser Anonymous() => new(false, []);
}

/// <summary>Repository im Speicher. Gelöschte Anreden bleiben wie in der Datenbank erhalten.</summary>
internal sealed class InMemorySalutationRepository : ISalutationRepository
{
    private static readonly DateTimeOffset DeletedAt = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    private readonly List<Salutation> _items = [];

    /// <summary>Alle Anreden einschliesslich der gelöschten.</summary>
    public IReadOnlyList<Salutation> All => _items;

    public int Updates { get; private set; }

    public Task<Salutation?> GetByIdAsync(SalutationId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(salutation => salutation.Id == id && !salutation.IsDeleted));

    public Task AddAsync(Salutation entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(Salutation entity) => Updates++;

    public void Remove(Salutation entity) => entity.MarkDeleted(DeletedAt, "anna");

    public Task<bool> ExistsAsync(SalutationId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(salutation => salutation.Id == id && !salutation.IsDeleted));

    public Task<IReadOnlyList<Salutation>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Salutation>>(_items.Where(salutation => !salutation.IsDeleted).ToList());

    public Task<IReadOnlyList<Salutation>> ListIncludingDeletedAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Salutation>>(_items.ToList());
}
