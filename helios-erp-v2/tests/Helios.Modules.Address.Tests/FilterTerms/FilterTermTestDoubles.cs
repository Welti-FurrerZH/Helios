using Helios.Modules.Address.Application.FilterTerms;
using Helios.Modules.Address.Domain.FilterTerms;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Address.Tests.FilterTerms;

/// <summary>Angemeldeter oder anonymer Benutzer mit einer festen Liste von Rechten.</summary>
internal sealed class FilterTermUser : ICurrentUser
{
    public const string Name = "anna";

    private FilterTermUser(bool isAuthenticated, IReadOnlyCollection<string> permissions)
    {
        IsAuthenticated = isAuthenticated;
        Permissions = permissions;
    }

    public UserId? Id => null;

    public string? UserName => IsAuthenticated ? Name : null;

    public TenantId? TenantId => null;

    public bool IsAuthenticated { get; }

    public IReadOnlyCollection<string> Permissions { get; }

    public bool HasPermission(string permission) => Permissions.Contains(permission);

    public static FilterTermUser With(params string[] permissions) => new(true, permissions);

    /// <summary>Darf die Maske lesen, ändern und darin löschen.</summary>
    public static FilterTermUser Editor() =>
        With(FilterTermPermissions.View, FilterTermPermissions.Edit, FilterTermPermissions.Delete);

    public static FilterTermUser Anonymous() => new(false, []);
}

/// <summary>Uhr, die stehen bleibt.</summary>
internal sealed class FilterTermClock(DateTimeOffset utcNow) : IDateTimeProvider
{
    public DateTimeOffset UtcNow { get; } = utcNow;

    public TimeZoneInfo SwissTimeZone => TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    public DateTimeOffset NowInSwitzerland => TimeZoneInfo.ConvertTime(UtcNow, SwissTimeZone);

    public DateOnly Today => DateOnly.FromDateTime(NowInSwitzerland.DateTime);
}

/// <summary>
/// Repository im Speicher. Gelöschte Gruppen bleiben wie in der Datenbank erhalten; eine Gruppe
/// wird immer mit allen ihren Begriffen geliefert, auch den gelöschten.
/// </summary>
internal sealed class InMemoryFilterTermGroupRepository : IFilterTermGroupRepository
{
    private static readonly DateTimeOffset DeletedAt = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    private readonly List<FilterTermGroup> _items = [];

    /// <summary>Alle Gruppen einschliesslich der gelöschten.</summary>
    public IReadOnlyList<FilterTermGroup> All => _items;

    public int Updates { get; private set; }

    /// <summary>Legt eine Gruppe unmittelbar ab.</summary>
    public FilterTermGroup Seed(int number, string name, int? legacyId = null)
    {
        var group = FilterTermGroup.Create(FilterTermGroupId.New(), number, name, legacyId);
        _items.Add(group);
        return group;
    }

    public Task<FilterTermGroup?> GetByIdAsync(FilterTermGroupId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(group => group.Id == id && !group.IsDeleted));

    public Task AddAsync(FilterTermGroup entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(FilterTermGroup entity) => Updates++;

    public void Remove(FilterTermGroup entity) => entity.MarkDeleted(DeletedAt, FilterTermUser.Name);

    public Task<bool> ExistsAsync(FilterTermGroupId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(group => group.Id == id && !group.IsDeleted));

    public Task<IReadOnlyList<FilterTermGroup>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<FilterTermGroup>>(_items.Where(group => !group.IsDeleted).ToList());

    public Task<IReadOnlyList<FilterTermGroup>> ListIncludingDeletedAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<FilterTermGroup>>(_items.ToList());
}
