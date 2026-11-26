using Helios.Modules.Quotation.Application.Contracts;
using Helios.Modules.Quotation.Domain.Contracts;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Quotation.Tests.Contracts;

/// <summary>Benutzer mit genau den angegebenen Berechtigungen.</summary>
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

    /// <summary>Benutzer mit Lese-, Änderungs- und Löschrecht auf die Maske «Vertrag».</summary>
    public static FakeCurrentUser Editor() =>
        new(ContractPermissions.View, ContractPermissions.Edit, ContractPermissions.Delete);

    /// <summary>Benutzer, der lesen und ändern, aber nicht löschen darf.</summary>
    public static FakeCurrentUser EditorWithoutDelete() => new(ContractPermissions.View, ContractPermissions.Edit);

    /// <summary>Benutzer, der die Maske nur lesen darf.</summary>
    public static FakeCurrentUser Reader() => new(ContractPermissions.View);

    /// <summary>Angemeldeter Benutzer ohne ein Recht auf die Maske «Vertrag».</summary>
    public static FakeCurrentUser SignedInOnly() => new();

    /// <summary>Kein angemeldeter Benutzer.</summary>
    public static FakeCurrentUser Anonymous() => new() { IsAuthenticated = false };
}

/// <summary>Uhr mit festem Zeitpunkt.</summary>
internal sealed class FixedClock : IDateTimeProvider
{
    public DateTimeOffset UtcNow { get; } = new(2026, 11, 12, 9, 0, 0, TimeSpan.Zero);

    public DateOnly Today => DateOnly.FromDateTime(UtcNow.UtcDateTime);

    public TimeZoneInfo SwissTimeZone => TimeZoneInfo.Utc;

    public DateTimeOffset NowInSwitzerland => UtcNow;
}

/// <summary>
/// Repository im Arbeitsspeicher. Es zählt, was die Handler damit tun. Löschen entfernt den
/// Vertrag aus der sichtbaren Liste, wie es der Löschfilter des echten Speichers tut.
/// </summary>
internal sealed class InMemoryContractRepository : IContractRepository
{
    private readonly List<Contract> _items = [];

    public IReadOnlyList<Contract> All => _items;

    public List<Contract> Removed { get; } = [];

    public int Updates { get; private set; }

    public Task<Contract?> GetByIdAsync(ContractId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(contract => contract.Id == id));

    public Task AddAsync(Contract entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(Contract entity) => Updates++;

    public void Remove(Contract entity)
    {
        _items.Remove(entity);
        Removed.Add(entity);
    }

    public Task<bool> ExistsAsync(ContractId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(contract => contract.Id == id));

    public Task<IReadOnlyList<Contract>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Contract>>(_items.ToList());
}
