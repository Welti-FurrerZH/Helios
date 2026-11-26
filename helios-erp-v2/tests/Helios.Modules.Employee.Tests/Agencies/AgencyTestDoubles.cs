using Helios.Modules.Employee.Application.Agencies;
using Helios.Modules.Employee.Domain.Agencies;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Employee.Tests.Agencies;

/// <summary>Benutzer mit genau den angegebenen Berechtigungen; angemeldet, ausser es ist anders verlangt.</summary>
internal sealed class AgencyTestUser : ICurrentUser
{
    private readonly HashSet<string> _permissions;

    public AgencyTestUser(params string[] permissions)
    {
        _permissions = new HashSet<string>(permissions, StringComparer.Ordinal);
    }

    public UserId? Id => null;

    public string? UserName => "anna";

    public TenantId? TenantId => null;

    public bool IsAuthenticated { get; init; } = true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);

    /// <summary>Benutzer mit Lese-, Änderungs- und Löschrecht auf die Maske «Agentur Kontakt».</summary>
    public static AgencyTestUser Editor() =>
        new(AgencyPermissions.View, AgencyPermissions.Edit, AgencyPermissions.Delete);

    /// <summary>Benutzer, der die Maske nur lesen darf.</summary>
    public static AgencyTestUser Reader() => new(AgencyPermissions.View);

    /// <summary>Angemeldeter Benutzer ohne jedes Recht auf die Maske.</summary>
    public static AgencyTestUser SignedInOnly() => new();

    /// <summary>Kein angemeldeter Benutzer.</summary>
    public static AgencyTestUser Anonymous() => new() { IsAuthenticated = false };
}

/// <summary>Repository im Arbeitsspeicher. Es zählt, was die Handler damit tun.</summary>
internal sealed class InMemoryAgencyRepository : IAgencyRepository
{
    private readonly List<Agency> _items = [];

    public IReadOnlyList<Agency> All => _items;

    public List<Agency> Removed { get; } = [];

    public int Updates { get; private set; }

    public Task<Agency?> GetByIdAsync(AgencyId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(agency => agency.Id == id));

    public Task AddAsync(Agency entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(Agency entity) => Updates++;

    public void Remove(Agency entity)
    {
        _items.Remove(entity);
        Removed.Add(entity);
    }

    public Task<bool> ExistsAsync(AgencyId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(agency => agency.Id == id));

    public Task<IReadOnlyList<Agency>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Agency>>(_items.ToList());

    /// <summary>Anzahl verweisender Agenturmitarbeiter je Agentur, vom Test gesetzt.</summary>
    public Dictionary<AgencyId, int> EmployeeUseCounts { get; } = [];

    /// <summary>Anzahl verweisender Agenturfahrzeuge je Agentur, vom Test gesetzt.</summary>
    public Dictionary<AgencyId, int> VehicleUseCounts { get; } = [];

    public Task<int> CountAgencyEmployeesAsync(AgencyId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(EmployeeUseCounts.GetValueOrDefault(id));

    public Task<int> CountAgencyVehiclesAsync(AgencyId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(VehicleUseCounts.GetValueOrDefault(id));
}

/// <summary>Beispieldaten der Tests.</summary>
internal static class AgencySamples
{
    public static readonly Guid Zurich = Guid.Parse("11111111-1111-7111-8111-111111111111");
    public static readonly Guid Basel = Guid.Parse("22222222-2222-7222-8222-222222222222");
    public static readonly Guid Switzerland = Guid.Parse("33333333-3333-7333-8333-333333333333");

    public static AgencyDetails Details(
        string? name = "Temporär AG",
        Guid? departmentId = null,
        bool isActive = true,
        string? email = "dispo@temporaer.example",
        TimeOnly? sendTime = null) =>
        new(
            name,
            "Frau Muster",
            "Bahnhofstrasse 1",
            "8000",
            "Zürich",
            Switzerland,
            "044 111 11 11",
            "044 111 11 12",
            email,
            "Guten Tag\nAnbei die Bestellung.",
            sendTime ?? new TimeOnly(15, 30),
            isActive,
            departmentId ?? Zurich);

    public static AgencyInput Input(
        string name = "Temporär AG",
        Guid? departmentId = null,
        string? email = "dispo@temporaer.example",
        string? sendTime = "15:30",
        bool isActive = true) =>
        new(
            name,
            "Frau Muster",
            "Bahnhofstrasse 1",
            "8000",
            "Zürich",
            Switzerland,
            "044 111 11 11",
            "044 111 11 12",
            email,
            "Guten Tag\nAnbei die Bestellung.",
            sendTime,
            isActive,
            departmentId ?? Zurich);
}
