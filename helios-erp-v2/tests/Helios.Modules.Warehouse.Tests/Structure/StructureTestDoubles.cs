using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Occupancy;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Structure;

/// <summary>
/// Lagerorte im Speicher (Paket LS): Repository und Leser des Baums zugleich. Wie bei EF (verfolgt)
/// liefert <see cref="GetAsync"/> dieselbe Instanz; der Baum entsteht bei jedem Laden aus den
/// nicht gelöschten Orten.
/// </summary>
internal sealed class FakeLocationStore : IStorageLocationRepository, IWarehouseTreeReader
{
    public List<StorageLocation> All { get; } = [];

    public int TreeLoads { get; private set; }

    public StorageLocation Put(StorageLocation location)
    {
        All.Add(location);
        return location;
    }

    public Task<LocationTree> LoadAsync(CancellationToken ct = default)
    {
        TreeLoads++;
        var nodes = All.Where(location => !location.IsDeleted)
            .Select(location => new LocationNode(
                location.Id,
                location.ParentId,
                location.Kind,
                location.Name,
                location.Number,
                location.IsBonded,
                location.IsFreeZone,
                location.IsCheckedIn,
                location.DepartmentId,
                location.Shares.Select(share => share.DepartmentId).ToList(),
                location.Version))
            .ToList();
        return Task.FromResult(new LocationTree(nodes));
    }

    public Task<StorageLocation?> GetAsync(StorageLocationId id, CancellationToken ct = default) =>
        Task.FromResult(All.FirstOrDefault(location => location.Id == id && !location.IsDeleted));

    public Task<IReadOnlyList<StorageLocation>> ListAsync(IReadOnlyCollection<StorageLocationId> ids, CancellationToken ct = default)
    {
        if (ids.Count > 500)
        {
            throw new ArgumentOutOfRangeException(nameof(ids), "Höchstens 500 Orte je Aufruf.");
        }

        return Task.FromResult<IReadOnlyList<StorageLocation>>(All.Where(location => ids.Contains(location.Id) && !location.IsDeleted).ToList());
    }

    public Task<IReadOnlyList<StorageLocation>> ListStructureAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<StorageLocation>>(All.Where(location => !location.IsDeleted).ToList());

    public Task<IReadOnlyList<StorageLocation>> ListChildrenAsync(StorageLocationId parentId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<StorageLocation>>(All.Where(location => location.ParentId == parentId && !location.IsDeleted).ToList());

    public Task<(IReadOnlyList<StorageLocation> Items, int Total)> ListContainersAsync(
        StorageLocationKind kind,
        string? search,
        int skip,
        int take,
        CancellationToken ct = default)
    {
        if (take is < 1 or > 500)
        {
            throw new ArgumentOutOfRangeException(nameof(take));
        }

        var matches = All
            .Where(location => location.Kind == kind && !location.IsDeleted)
            .Where(location => search is null
                || location.Number.Contains(search, StringComparison.OrdinalIgnoreCase)
                || location.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
            .OrderBy(location => location.Number, StringComparer.Ordinal)
            .ThenBy(location => location.Id.Value)
            .ToList();
        IReadOnlyList<StorageLocation> page = matches.Skip(skip).Take(take).ToList();
        return Task.FromResult((page, matches.Count));
    }

    public Task<StorageLocation?> FindByLegacyMappingIdAsync(int legacyMappingId, CancellationToken ct = default) =>
        Task.FromResult(All.FirstOrDefault(location => location.LegacyMappingId == legacyMappingId));

    public void Add(StorageLocation location) => All.Add(location);

    public void Update(StorageLocation location)
    {
        // Verfolgt: nichts zu tun.
    }

    /// <summary>Orte, die ein Befehl ohne geänderte Felder des Orts zum Schreiben markiert hat (<see cref="Touch"/>).</summary>
    public List<StorageLocationId> Touched { get; } = [];

    /// <summary>
    /// Wie das gewünschte <c>IStorageLocationRepository.Touch</c> (Lagerkern, vom Koordinator nachzutragen):
    /// Sobald die Schnittstelle die Methode hat, setzt diese öffentliche Methode sie für die Tests um.
    /// </summary>
    public void Touch(StorageLocation location) => Touched.Add(location.Id);

    public void Remove(StorageLocation location) => location.MarkDeleted(DateTimeOffset.UnixEpoch, "test");
}

/// <summary>Bestände im Speicher; prüft die Grenze von 500 Orten bzw. Artikeln je Aufruf.</summary>
internal sealed class FakeStock : IStockRepository
{
    public List<StockBalance> Balances { get; } = [];

    public int MaxIdsPerCall { get; private set; }

    /// <summary>Aufrufe von <see cref="ListAtAsync"/> (bei EF verfolgt).</summary>
    public int TrackedReads { get; private set; }

    public StockBalance Put(StorageLocation location, Guid itemId, decimal quantity, DateTimeOffset? storedSince = null)
    {
        var balance = StockBalance.Open(StockBalanceId.New(), location.Id, itemId, quantity, storedSince ?? new DateTimeOffset(2026, 3, 1, 8, 0, 0, TimeSpan.Zero));
        Balances.Add(balance);
        return balance;
    }

    public Task<IReadOnlyList<StockBalance>> ListAtAsync(IReadOnlyCollection<StorageLocationId> locationIds, CancellationToken ct = default)
    {
        Track(locationIds.Count);
        TrackedReads++;
        return Task.FromResult<IReadOnlyList<StockBalance>>(Balances.Where(balance => locationIds.Contains(balance.LocationId)).ToList());
    }

    /// <summary>
    /// Wie das gewünschte <c>IStockRepository.LocationsWithStockAsync</c> (Lagerkern, vom Koordinator
    /// nachzutragen): nur die Ids der Orte mit Bestand ungleich 0, ohne Verfolgung.
    /// </summary>
    public Task<IReadOnlySet<StorageLocationId>> LocationsWithStockAsync(IReadOnlyCollection<StorageLocationId> locationIds, CancellationToken ct = default)
    {
        Track(locationIds.Count);
        return Task.FromResult<IReadOnlySet<StorageLocationId>>(Balances
            .Where(balance => locationIds.Contains(balance.LocationId) && balance.Quantity != 0m)
            .Select(balance => balance.LocationId)
            .ToHashSet());
    }

    public Task<IReadOnlyList<StockBalance>> ListOfItemAsync(Guid itemId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<StockBalance>>(Balances.Where(balance => balance.ItemId == itemId).ToList());

    public Task<IReadOnlyList<StockBalance>> ListOfItemsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken ct = default)
    {
        Track(itemIds.Count);
        return Task.FromResult<IReadOnlyList<StockBalance>>(Balances.Where(balance => itemIds.Contains(balance.ItemId)).ToList());
    }

    public Task<StockBalance?> FindAsync(StorageLocationId locationId, Guid itemId, CancellationToken ct = default) =>
        Task.FromResult(Balances.FirstOrDefault(balance => balance.LocationId == locationId && balance.ItemId == itemId));

    public Task<bool> BookingExistsAsync(Guid bookingId, CancellationToken ct = default) => throw new NotSupportedException();

    public Task<IReadOnlyList<StockMovement>> ListBookingAsync(Guid bookingId, CancellationToken ct = default) => throw new NotSupportedException();

    public Task<IReadOnlyList<StockMovement>> ListPendingSyncAsync(int take, CancellationToken ct = default) => throw new NotSupportedException();

    public void Add(StockBalance balance) => throw new NotSupportedException("Die Lagerstruktur bucht nicht.");

    public void Remove(StockBalance balance) => throw new NotSupportedException("Die Lagerstruktur bucht nicht.");

    public void Add(StockMovement movement) => throw new NotSupportedException("Die Lagerstruktur bucht nicht.");

    private void Track(int count)
    {
        if (count > 500)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "Höchstens 500 je Aufruf.");
        }

        MaxIdsPerCall = Math.Max(MaxIdsPerCall, count);
    }
}

/// <summary>Belegungen im Speicher (nur lesen; geschrieben werden sie vom Kundenlager).</summary>
internal sealed class FakeOccupancies : ILocationOccupancyRepository
{
    public List<LocationOccupancy> Entries { get; } = [];

    public LocationOccupancy Put(StorageLocation location, Guid? customerId, int? orderNumber, decimal quantity, Guid? itemId = null)
    {
        var entry = LocationOccupancy.Create(Guid.NewGuid(), location.Id, customerId, null, orderNumber, itemId, quantity, LocationOccupancy.SourceMigration);
        Entries.Add(entry);
        return entry;
    }

    public Task<IReadOnlyList<LocationOccupancy>> ListAtAsync(IReadOnlyCollection<StorageLocationId> ids, CancellationToken ct = default)
    {
        Limit(ids.Count);
        return Task.FromResult<IReadOnlyList<LocationOccupancy>>(Entries.Where(entry => ids.Contains(entry.LocationId)).ToList());
    }

    public Task<IReadOnlySet<StorageLocationId>> OccupiedAsync(IReadOnlyCollection<StorageLocationId> ids, CancellationToken ct = default)
    {
        Limit(ids.Count);
        return Task.FromResult<IReadOnlySet<StorageLocationId>>(Entries.Where(entry => ids.Contains(entry.LocationId)).Select(entry => entry.LocationId).ToHashSet());
    }

    public Task ReplaceAsync(StorageLocationId locationId, IReadOnlyList<LocationOccupancy> entries, CancellationToken ct = default) =>
        throw new NotSupportedException("Die Lagerstruktur schreibt keine Belegung (Gesamtplan G-W04).");

    private static void Limit(int count)
    {
        if (count > 500)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "Höchstens 500 Orte je Aufruf.");
        }
    }
}

/// <summary>Namen im Speicher.</summary>
internal sealed class FakeNames : IWarehouseNames
{
    public bool IsAvailable { get; set; } = true;

    public Dictionary<Guid, Guid> UserDepartments { get; } = [];

    public List<WarehouseCustomer> Customers { get; } = [];

    public List<WarehouseDepartment> Departments { get; } = [];

    public void AddDepartment(Guid id, string name) => Departments.Add(new WarehouseDepartment(id, null, Departments.Count + 1, name, false, []));

    public void AddCustomer(Guid id, string name) => Customers.Add(new WarehouseCustomer(id, Customers.Count + 1, name, null, true, false));

    public Task<IReadOnlyList<WarehouseCustomer>> GetCustomersAsync(IReadOnlyCollection<Guid> customerIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WarehouseCustomer>>(Customers.Where(customer => customerIds.Contains(customer.Id)).ToList());

    public Task<IReadOnlyList<WarehouseAddress>> GetAddressesAsync(IReadOnlyCollection<Guid> addressIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WarehouseAddress>>([]);

    public Task<IReadOnlyList<WarehouseDossier>> GetDossiersAsync(IReadOnlyCollection<Guid> dossierIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WarehouseDossier>>([]);

    public Task<Guid?> GetUserDepartmentIdAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<Guid?>(UserDepartments.TryGetValue(userId, out var department) ? department : null);

    public Task<IReadOnlyList<WarehouseUserName>> GetUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WarehouseUserName>>([]);

    public Task<IReadOnlyList<WarehouseDepartment>> GetDepartmentsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WarehouseDepartment>>(Departments);
}

/// <summary>Artikelstamm im Speicher.</summary>
internal sealed class FakeItems : IWarehouseItemCatalog
{
    public bool IsAvailable { get; set; } = true;

    public List<WarehouseItem> Items { get; } = [];

    public Guid Add(string name, int groupTypeNumber)
    {
        var id = Guid.NewGuid();
        Items.Add(new WarehouseItem(id, $"A{Items.Count + 1}", name, groupTypeNumber, false, null, null, false, false, false, true));
        return id;
    }

    public Task<IReadOnlyList<WarehouseItem>> GetManyAsync(IReadOnlyCollection<Guid> itemIds, string language, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WarehouseItem>>(IsAvailable ? Items.Where(item => itemIds.Contains(item.Id)).ToList() : []);
}

/// <summary>Benutzer für die Tests der Lagerstruktur.</summary>
internal static class StructureUsers
{
    /// <summary>Alle Rechte der Maske, ohne Administrator.</summary>
    public static readonly string[] Editor =
        [WarehousePermissions.StockView, WarehousePermissions.StockEdit, WarehousePermissions.StockDelete];

    /// <summary>Alle Rechte der Maske und Administrator.</summary>
    public static readonly string[] Administrator =
        [WarehousePermissions.StockView, WarehousePermissions.StockEdit, WarehousePermissions.StockDelete, WarehousePermissions.Administrator];

    /// <summary>Ein angemeldeter Benutzer mit diesen Rechten; mit Bereich, wenn <paramref name="names"/> und <paramref name="department"/> gegeben sind.</summary>
    public static ICurrentUser User(FakeNames? names, Guid? department, params string[] permissions)
    {
        var userId = Guid.NewGuid();
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(true);
        user.Id.Returns(new UserId(userId));
        user.HasPermission(Arg.Any<string>()).Returns(call => permissions.Contains(call.Arg<string>()));
        if (names is not null && department is { } value)
        {
            names.UserDepartments[userId] = value;
        }

        return user;
    }

    /// <summary>Nicht angemeldet.</summary>
    public static ICurrentUser Anonymous()
    {
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(false);
        user.HasPermission(Arg.Any<string>()).Returns(false);
        return user;
    }
}
