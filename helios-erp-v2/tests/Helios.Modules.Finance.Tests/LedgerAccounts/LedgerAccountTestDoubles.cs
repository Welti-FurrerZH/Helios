using Helios.Modules.Finance.Application.LedgerAccounts;
using Helios.Modules.Finance.Domain.LedgerAccounts;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Finance.Tests.LedgerAccounts;

/// <summary>Benutzer mit genau den angegebenen Berechtigungen; angemeldet, ausser bei <see cref="Anonymous"/>.</summary>
internal sealed class FakeLedgerUser : ICurrentUser
{
    private readonly HashSet<string> _permissions;

    public FakeLedgerUser(params string[] permissions)
    {
        _permissions = new HashSet<string>(permissions, StringComparer.Ordinal);
    }

    public UserId? Id => null;

    public string? UserName => IsAuthenticated ? "anna" : null;

    public TenantId? TenantId => null;

    public bool IsAuthenticated { get; private init; } = true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);

    /// <summary>Benutzer mit Lese-, Änderungs- und Löschrecht auf die Maske «Buchungskonto».</summary>
    public static FakeLedgerUser Editor() =>
        new(LedgerAccountPermissions.View, LedgerAccountPermissions.Edit, LedgerAccountPermissions.Delete);

    /// <summary>Benutzer, der die Maske nur lesen darf.</summary>
    public static FakeLedgerUser Reader() => new(LedgerAccountPermissions.View);

    /// <summary>Angemeldeter Benutzer ohne ein Recht auf die Maske.</summary>
    public static FakeLedgerUser WithoutPermissions() => new();

    /// <summary>Niemand ist angemeldet.</summary>
    public static FakeLedgerUser Anonymous() => new() { IsAuthenticated = false };
}

/// <summary>Repository im Arbeitsspeicher. Es zählt, was die Handler damit tun.</summary>
internal sealed class InMemoryLedgerAccountRepository : ILedgerAccountRepository
{
    private readonly List<LedgerAccount> _items = [];

    public IReadOnlyList<LedgerAccount> All => _items;

    public List<LedgerAccount> Removed { get; } = [];

    public int Updates { get; private set; }

    public Task<LedgerAccount?> GetByIdAsync(LedgerAccountId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(account => account.Id == id));

    public Task AddAsync(LedgerAccount entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(LedgerAccount entity) => Updates++;

    public void Remove(LedgerAccount entity)
    {
        _items.Remove(entity);
        Removed.Add(entity);
    }

    public Task<bool> ExistsAsync(LedgerAccountId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(account => account.Id == id));

    public Task<IReadOnlyList<LedgerAccount>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<LedgerAccount>>(_items.ToList());
}
