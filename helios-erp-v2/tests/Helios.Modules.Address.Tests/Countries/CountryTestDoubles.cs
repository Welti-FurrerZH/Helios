using Helios.Modules.Address.Domain.Countries;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Address.Tests.Countries;

/// <summary>Angemeldeter oder anonymer Benutzer ohne Rechte: Die Länder verlangen nur eine Anmeldung.</summary>
internal sealed class CountryTestUser(bool isAuthenticated) : ICurrentUser
{
    public UserId? Id => null;

    public string? UserName => IsAuthenticated ? "anna" : null;

    public TenantId? TenantId => null;

    public bool IsAuthenticated { get; } = isAuthenticated;

    public IReadOnlyCollection<string> Permissions => [];

    public bool HasPermission(string permission) => false;

    public static CountryTestUser SignedIn() => new(true);

    public static CountryTestUser Anonymous() => new(false);
}

/// <summary>Repository im Speicher. Gelöschte Länder bleiben wie in der Datenbank erhalten.</summary>
internal sealed class InMemoryCountryRepository : ICountryRepository
{
    private static readonly DateTimeOffset DeletedAt = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    private readonly List<Country> _items = [];

    public Country Add(Country country)
    {
        _items.Add(country);
        return country;
    }

    /// <summary>Markiert das Land als gelöscht, wie es die Datenübernahme für alte Zeilen mit Status «D» tut.</summary>
    public static void Delete(Country country) => country.MarkDeleted(DeletedAt, "anna");

    public Task<IReadOnlyList<Country>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Country>>(_items.Where(country => !country.IsDeleted).ToList());

    public Task<IReadOnlyList<Country>> ListIncludingDeletedAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Country>>(_items.ToList());

    public Task<Country?> FindIncludingDeletedAsync(CountryId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(country => country.Id == id));
}
