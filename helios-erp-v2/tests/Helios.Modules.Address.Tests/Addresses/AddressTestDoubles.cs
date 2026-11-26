using Helios.Modules.Address.Application.Addresses;
using Helios.Modules.Address.Domain.Addresses;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Address.Tests.Addresses;

/// <summary>Angemeldeter oder anonymer Benutzer mit einer festen Liste von Rechten.</summary>
internal sealed class AddressTestUser : ICurrentUser
{
    public const string Name = "anna";

    private AddressTestUser(bool isAuthenticated, IReadOnlyCollection<string> permissions)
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

    public static AddressTestUser With(params string[] permissions) => new(true, permissions);

    /// <summary>Darf die Maske lesen, ändern und löschen.</summary>
    public static AddressTestUser Editor() =>
        With(AddressPermissions.View, AddressPermissions.Edit, AddressPermissions.Delete);

    /// <summary>Wie <see cref="Editor"/>, dazu das Kennzeichen «Administrator»: darf «Aktiv» ändern.</summary>
    public static AddressTestUser Administrator() =>
        With(AddressPermissions.View, AddressPermissions.Edit, AddressPermissions.Delete, AddressPermissions.Administrator);

    public static AddressTestUser Anonymous() => new(false, []);
}

internal sealed class AddressTestClock(DateTimeOffset utcNow) : IDateTimeProvider
{
    public DateTimeOffset UtcNow { get; } = utcNow;

    public TimeZoneInfo SwissTimeZone => TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    public DateTimeOffset NowInSwitzerland => TimeZoneInfo.ConvertTime(UtcNow, SwissTimeZone);

    public DateOnly Today => DateOnly.FromDateTime(NowInSwitzerland.DateTime);
}

/// <summary>
/// Repository im Speicher. Gelöschte Adressen bleiben wie in der Datenbank erhalten. Die Suche
/// bildet die Regeln der Datenbankabfrage nach, soweit die Handler-Tests sie brauchen.
/// </summary>
internal sealed class InMemoryAddressEntryRepository : IAddressEntryRepository
{
    private static readonly DateTimeOffset DeletedAt = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    private readonly List<AddressEntry> _items = [];

    /// <summary>Alle Adressen einschliesslich der gelöschten.</summary>
    public IReadOnlyList<AddressEntry> All => _items;

    public int Updates { get; private set; }

    /// <summary>Die Kriterien des letzten Aufrufs von <see cref="SearchAsync"/>.</summary>
    public AddressSearchCriteria? LastCriteria { get; private set; }

    /// <summary>Wie oft <see cref="ListByIdsIncludingDeletedAsync"/> aufgerufen wurde (ein Aufruf = ein Datenbankzugriff).</summary>
    public int ByIdsCalls { get; private set; }

    /// <summary>Die Ids des letzten Aufrufs von <see cref="ListByIdsIncludingDeletedAsync"/>.</summary>
    public IReadOnlyCollection<AddressEntryId>? LastIds { get; private set; }

    public AddressEntry Seed(int number, string name, string firstName = "", string city = "", Action<AddressDataBuilder>? configure = null, int? legacyId = null)
    {
        var builder = new AddressDataBuilder { Name = name, FirstName = firstName, City = city };
        configure?.Invoke(builder);
        var address = AddressEntry.Create(AddressEntryId.New(), number, builder.Build(), legacyId);
        _items.Add(address);
        return address;
    }

    public Task<AddressEntry?> GetByIdAsync(AddressEntryId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(address => address.Id == id && !address.IsDeleted));

    public Task AddAsync(AddressEntry entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(AddressEntry entity) => Updates++;

    public void Remove(AddressEntry entity) => entity.MarkDeleted(DeletedAt, AddressTestUser.Name);

    public Task<bool> ExistsAsync(AddressEntryId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(address => address.Id == id && !address.IsDeleted));

    public Task<AddressSearchResult> SearchAsync(AddressSearchCriteria criteria, int skip, int take, CancellationToken cancellationToken = default)
    {
        LastCriteria = criteria;

        var words = (criteria.Text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var matches = _items
            .Where(address => !address.IsDeleted)
            .Where(address => words.All(word =>
                Has(address.Name, word) || Has(address.FirstName, word) || Has(address.ShortName, word)
                || Has(address.City, word) || Has(address.Zip, word)
                || (int.TryParse(word, out var number) && address.Number == number)))
            .Where(address => criteria.Number is null || address.Number == criteria.Number)
            .Where(address => string.IsNullOrWhiteSpace(criteria.Name) || Has(address.Name, criteria.Name.Trim()))
            .Where(address => string.IsNullOrWhiteSpace(criteria.City) || Has(address.City, criteria.City.Trim()))
            .Where(address => criteria.AnyCategoryTermIds.Count == 0 || address.CategoryTermIds.Any(id => criteria.AnyCategoryTermIds.Contains(id)))
            .Where(address => !address.CategoryTermIds.Any(id => criteria.NoCategoryTermIds.Contains(id)))
            .Where(address => criteria.IsActive is null || address.IsActive == criteria.IsActive)
            .Where(address => criteria.IsBusiness is null || address.IsBusiness == criteria.IsBusiness)
            .Where(address => criteria.IsAgent is null || address.IsAgent == criteria.IsAgent)
            .OrderBy(address => address.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(address => address.FirstName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(address => address.Number)
            .ToList();

        return Task.FromResult(new AddressSearchResult(matches.Skip(skip).Take(take).ToList(), matches.Count));
    }

    public Task<AddressEntry?> FindIncludingDeletedAsync(AddressEntryId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(address => address.Id == id));

    /// <summary>Wie die Datenbank: ohne bestimmte Reihenfolge, hier bewusst umgekehrt zur Anlage.</summary>
    public Task<IReadOnlyList<AddressEntry>> ListByIdsIncludingDeletedAsync(
        IReadOnlyCollection<AddressEntryId> ids,
        CancellationToken cancellationToken = default)
    {
        ByIdsCalls++;
        LastIds = ids;
        IReadOnlyList<AddressEntry> found = _items.Where(address => ids.Contains(address.Id)).Reverse().ToList();
        return Task.FromResult(found);
    }

    public Task<int> NextNumberAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Count == 0 ? 1 : _items.Max(address => address.Number) + 1);

    private static bool Has(string value, string part) => value.Contains(part, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Angaben einer Adresse für Tests, mit sinnvollen Vorgaben.</summary>
internal sealed class AddressDataBuilder
{
    public string? Name { get; set; } = "Muster AG";

    public string? FirstName { get; set; }

    public string? Street { get; set; }

    public string? HouseNumber { get; set; }

    public string? Zip { get; set; }

    public string? City { get; set; }

    public string? Language { get; set; }

    public bool IsActive { get; set; } = true;

    public bool IsBusiness { get; set; }

    public bool IsAgent { get; set; }

    public bool IsAddressCorrected { get; set; }

    public IReadOnlyList<Guid> CategoryTermIds { get; set; } = [];

    public AddressData Build() =>
        new()
        {
            Name = Name,
            FirstName = FirstName,
            Street = Street,
            HouseNumber = HouseNumber,
            Zip = Zip,
            City = City,
            Language = Language,
            IsActive = IsActive,
            IsBusiness = IsBusiness,
            IsAgent = IsAgent,
            IsAddressCorrected = IsAddressCorrected,
            CategoryTermIds = CategoryTermIds,
        };
}
