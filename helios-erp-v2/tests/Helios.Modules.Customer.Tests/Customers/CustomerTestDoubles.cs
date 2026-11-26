using Helios.Modules.Customer.Application.Customers;
using Helios.Modules.Customer.Domain.Customers;
using Helios.Modules.Customer.Domain.Groups;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Customer.Tests.Customers;

/// <summary>Benutzer mit genau den angegebenen Berechtigungen; angemeldet oder nicht.</summary>
internal sealed class CustomerTestUser : ICurrentUser
{
    private readonly HashSet<string> _permissions;

    public CustomerTestUser(params string[] permissions)
    {
        _permissions = new HashSet<string>(permissions, StringComparer.Ordinal);
    }

    public UserId? Id => null;

    public string? UserName => "anna";

    public TenantId? TenantId => null;

    public bool IsAuthenticated { get; init; } = true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);

    /// <summary>Benutzer mit Lese-, Änderungs- und Löschrecht auf die Maske «Kunde».</summary>
    public static CustomerTestUser Editor() =>
        new(CustomerPermissions.View, CustomerPermissions.Edit, CustomerPermissions.Delete);

    /// <summary>Wie <see cref="Editor"/>, dazu das Kennzeichen «Administrator»: darf «Aktiv» ändern.</summary>
    public static CustomerTestUser Administrator() =>
        new(CustomerPermissions.View, CustomerPermissions.Edit, CustomerPermissions.Delete, CustomerPermissions.Administrator);

    /// <summary>Benutzer, der die Maske nur lesen darf.</summary>
    public static CustomerTestUser Reader() => new(CustomerPermissions.View);

    /// <summary>Angemeldet, aber ohne Recht auf die Maske «Kunde».</summary>
    public static CustomerTestUser SignedInOnly() => new();

    /// <summary>Niemand ist angemeldet.</summary>
    public static CustomerTestUser Anonymous() => new() { IsAuthenticated = false };
}

/// <summary>
/// Repository im Arbeitsspeicher. Es sucht wie das echte (Wörter im Namen oder als Nummer,
/// Sortierung nach Name und Kundennummer) und zählt, was die Handler damit tun.
/// </summary>
internal sealed class InMemoryCustomerEntryRepository : ICustomerEntryRepository
{
    private readonly List<CustomerEntry> _items = [];
    private readonly List<CustomerEntry> _removed = [];

    public IReadOnlyList<CustomerEntry> All => _items;

    public IReadOnlyList<CustomerEntry> Removed => _removed;

    public int Updates { get; private set; }

    public CustomerSearchCriteria? LastCriteria { get; private set; }

    /// <summary>Wie oft <see cref="ListByIdsIncludingDeletedAsync"/> aufgerufen wurde (ein Aufruf = ein Datenbankzugriff).</summary>
    public int ByIdsCalls { get; private set; }

    /// <summary>Die Ids des letzten Aufrufs von <see cref="ListByIdsIncludingDeletedAsync"/>.</summary>
    public IReadOnlyCollection<CustomerEntryId>? LastIds { get; private set; }

    public Task<CustomerEntry?> GetByIdAsync(CustomerEntryId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(customer => customer.Id == id));

    public Task AddAsync(CustomerEntry entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(CustomerEntry entity) => Updates++;

    public void Remove(CustomerEntry entity)
    {
        _items.Remove(entity);
        _removed.Add(entity);
    }

    public Task<bool> ExistsAsync(CustomerEntryId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(customer => customer.Id == id));

    public Task<CustomerSearchResult> SearchAsync(
        CustomerSearchCriteria criteria,
        int skip,
        int take,
        CancellationToken cancellationToken = default)
    {
        LastCriteria = criteria;

        var words = (criteria.Text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var matches = _items
            .Where(customer => words.All(word =>
                customer.Name.Contains(word, StringComparison.OrdinalIgnoreCase)
                || (int.TryParse(word, out var number) && (customer.Number == number || customer.AddressNumber == number))))
            .Where(customer => criteria.GroupId is null || customer.GroupId == criteria.GroupId)
            .Where(customer => criteria.TypeNumber is null || customer.TypeNumber == criteria.TypeNumber)
            .Where(customer => criteria.DepartmentId is null || customer.DepartmentId == criteria.DepartmentId)
            .Where(customer => criteria.AddressId is null || customer.AddressId == criteria.AddressId)
            .Where(customer => criteria.IsActive is null || customer.IsActive == criteria.IsActive)
            .Where(customer => criteria.IsBlocked is null || customer.IsBlocked == criteria.IsBlocked)
            .OrderBy(customer => customer.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(customer => customer.Number)
            .ToList();

        return Task.FromResult(new CustomerSearchResult(matches.Skip(skip).Take(take).ToList(), matches.Count));
    }

    public Task<CustomerEntry?> FindIncludingDeletedAsync(CustomerEntryId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Concat(_removed).FirstOrDefault(customer => customer.Id == id));

    /// <summary>Wie die Datenbank: ohne bestimmte Reihenfolge, hier bewusst umgekehrt zur Anlage.</summary>
    public Task<IReadOnlyList<CustomerEntry>> ListByIdsIncludingDeletedAsync(
        IReadOnlyCollection<CustomerEntryId> ids,
        CancellationToken cancellationToken = default)
    {
        ByIdsCalls++;
        LastIds = ids;
        IReadOnlyList<CustomerEntry> found = _items.Concat(_removed).Where(customer => ids.Contains(customer.Id)).Reverse().ToList();
        return Task.FromResult(found);
    }

    public Task<int> NextNumberAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Concat(_removed).Select(customer => customer.Number).DefaultIfEmpty(0).Max() + 1);

    public Task<bool> AnyInGroupAsync(CustomerGroupId groupId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(customer => customer.GroupId == groupId));
}
