using Helios.Modules.Employee.Application.AgencyResources;
using Helios.Modules.Employee.Application.Functions;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Employee.Tests.Functions;

/// <summary>Benutzer mit genau den angegebenen Berechtigungen; angemeldet, ausser es ist anders verlangt.</summary>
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

    /// <summary>
    /// Benutzer mit Lese-, Änderungs- und Löschrecht auf die Maske «Funktion», aber ohne das
    /// Kennzeichen «Administrator»: «Aktiv» schaltet er nicht.
    /// </summary>
    public static FakeCurrentUser Editor() =>
        new(ResourceFunctionPermissions.View, ResourceFunctionPermissions.Edit, ResourceFunctionPermissions.Delete);

    /// <summary>Wie <see cref="Editor"/>, zusätzlich Administrator.</summary>
    public static FakeCurrentUser Administrator() =>
        new(
            ResourceFunctionPermissions.View,
            ResourceFunctionPermissions.Edit,
            ResourceFunctionPermissions.Delete,
            AdministratorPermission.Key);

    /// <summary>Benutzer, der die Maske nur lesen darf.</summary>
    public static FakeCurrentUser Reader() => new(ResourceFunctionPermissions.View);

    /// <summary>Angemeldeter Benutzer ohne jedes Recht auf die Maske.</summary>
    public static FakeCurrentUser SignedInOnly() => new();

    /// <summary>Kein angemeldeter Benutzer.</summary>
    public static FakeCurrentUser Anonymous() => new() { IsAuthenticated = false };
}

/// <summary>Repository im Arbeitsspeicher. Es zählt, was die Handler damit tun.</summary>
internal sealed class InMemoryResourceFunctionRepository : IResourceFunctionRepository
{
    /// <summary>Anzahl verweisender Fahrzeuge je Eintrag, vom Test gesetzt.</summary>
    public Dictionary<ResourceFunctionId, int> UseCounts { get; } = [];

    /// <summary>Anzahl verweisender Agenturfahrzeuge je Eintrag, vom Test gesetzt.</summary>
    public Dictionary<ResourceFunctionId, int> AgencyVehicleUseCounts { get; } = [];

    /// <summary>Anzahl verweisender Agenturmitarbeiter (Fähigkeit) je Eintrag, vom Test gesetzt.</summary>
    public Dictionary<ResourceFunctionId, int> AgencyEmployeeUseCounts { get; } = [];

    /// <summary>Anzahl Mitarbeiter mit dieser Qualifikation je Eintrag, vom Test gesetzt.</summary>
    public Dictionary<ResourceFunctionId, int> StaffMemberUseCounts { get; } = [];

    public Task<int> CountVehiclesAsync(ResourceFunctionId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(UseCounts.GetValueOrDefault(id));

    public Task<int> CountAgencyVehiclesAsync(ResourceFunctionId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(AgencyVehicleUseCounts.GetValueOrDefault(id));

    public Task<int> CountAgencyEmployeesAsync(ResourceFunctionId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(AgencyEmployeeUseCounts.GetValueOrDefault(id));

    public Task<int> CountStaffMembersAsync(ResourceFunctionId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(StaffMemberUseCounts.GetValueOrDefault(id));

    private readonly List<ResourceFunction> _items = [];

    public IReadOnlyList<ResourceFunction> All => _items;

    public List<ResourceFunction> Removed { get; } = [];

    public int Updates { get; private set; }

    public Task<ResourceFunction?> GetByIdAsync(ResourceFunctionId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(function => function.Id == id));

    public Task AddAsync(ResourceFunction entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(ResourceFunction entity) => Updates++;

    public void Remove(ResourceFunction entity)
    {
        _items.Remove(entity);
        Removed.Add(entity);
    }

    public Task<bool> ExistsAsync(ResourceFunctionId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(function => function.Id == id));

    public Task<IReadOnlyList<ResourceFunction>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ResourceFunction>>(_items.ToList());
}
