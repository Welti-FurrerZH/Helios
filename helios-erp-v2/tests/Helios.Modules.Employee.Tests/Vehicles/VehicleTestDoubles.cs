using Helios.Modules.Employee.Application.AgencyResources;
using Helios.Modules.Employee.Application.Vehicles;
using Helios.Modules.Employee.Domain.Vehicles;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Employee.Tests.Vehicles;

/// <summary>Benutzer mit genau den angegebenen Berechtigungen; angemeldet, ausser es ist anders verlangt.</summary>
internal sealed class VehicleTestUser : ICurrentUser
{
    private readonly HashSet<string> _permissions;

    public VehicleTestUser(params string[] permissions)
    {
        _permissions = new HashSet<string>(permissions, StringComparer.Ordinal);
    }

    public UserId? Id => null;

    public string? UserName => "anna";

    public TenantId? TenantId => null;

    public bool IsAuthenticated { get; init; } = true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);

    /// <summary>
    /// Benutzer mit Lese-, Änderungs- und Löschrecht auf die Maske «Fahrzeug», aber ohne das
    /// Kennzeichen «Administrator»: «Aktiv» schaltet er nicht.
    /// </summary>
    public static VehicleTestUser Editor() =>
        new(VehiclePermissions.View, VehiclePermissions.Edit, VehiclePermissions.Delete);

    /// <summary>Wie <see cref="Editor"/>, zusätzlich Administrator.</summary>
    public static VehicleTestUser Administrator() =>
        new(VehiclePermissions.View, VehiclePermissions.Edit, VehiclePermissions.Delete, AdministratorPermission.Key);

    /// <summary>Benutzer, der die Maske nur lesen darf.</summary>
    public static VehicleTestUser Reader() => new(VehiclePermissions.View);

    /// <summary>Angemeldeter Benutzer ohne jedes Recht auf die Maske.</summary>
    public static VehicleTestUser SignedInOnly() => new();

    /// <summary>Kein angemeldeter Benutzer.</summary>
    public static VehicleTestUser Anonymous() => new() { IsAuthenticated = false };
}

/// <summary>Repository der Fahrzeuge im Arbeitsspeicher. Es zählt, was die Handler damit tun.</summary>
internal sealed class InMemoryVehicleRepository : IVehicleRepository
{
    private readonly List<Vehicle> _items = [];

    public IReadOnlyList<Vehicle> All => _items;

    public List<Vehicle> Removed { get; } = [];

    public int Updates { get; private set; }

    public Task<Vehicle?> GetByIdAsync(VehicleId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(vehicle => vehicle.Id == id));

    public Task AddAsync(Vehicle entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(Vehicle entity) => Updates++;

    public void Remove(Vehicle entity)
    {
        _items.Remove(entity);
        Removed.Add(entity);
    }

    public Task<bool> ExistsAsync(VehicleId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(vehicle => vehicle.Id == id));

    public Task<IReadOnlyList<Vehicle>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Vehicle>>(_items.ToList());
}

/// <summary>Repository der Ausfälle im Arbeitsspeicher.</summary>
internal sealed class InMemoryVehicleLeaveRepository : IVehicleLeaveRepository
{
    private readonly List<VehicleLeave> _items = [];

    public IReadOnlyList<VehicleLeave> All => _items;

    public List<VehicleLeave> Removed { get; } = [];

    public int Updates { get; private set; }

    public Task<VehicleLeave?> GetByIdAsync(VehicleLeaveId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(leave => leave.Id == id));

    public Task AddAsync(VehicleLeave entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(VehicleLeave entity) => Updates++;

    public void Remove(VehicleLeave entity)
    {
        _items.Remove(entity);
        Removed.Add(entity);
    }

    public Task<bool> ExistsAsync(VehicleLeaveId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(leave => leave.Id == id));

    public Task<IReadOnlyList<VehicleLeave>> ListForVehicleAsync(
        VehicleId vehicleId,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<VehicleLeave>>(
            _items.Where(leave => leave.VehicleId == vehicleId && leave.Date >= from && leave.Date <= to).ToList());

    public Task<IReadOnlyList<VehicleLeave>> ListInRangeAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<VehicleLeave>>(
            _items.Where(leave => leave.Date >= from && leave.Date <= to).ToList());
}
