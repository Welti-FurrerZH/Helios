using Helios.Modules.Employee.Application.AgencyEmployees;
using Helios.Modules.Employee.Application.AgencyResources;
using Helios.Modules.Employee.Domain.Agencies;
using Helios.Modules.Employee.Domain.AgencyEmployees;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Employee.Tests.AgencyEmployees;

/// <summary>Benutzer mit genau den angegebenen Berechtigungen; angemeldet, ausser es ist anders verlangt.</summary>
internal sealed class AgencyEmployeeTestUser : ICurrentUser
{
    private readonly HashSet<string> _permissions;

    public AgencyEmployeeTestUser(params string[] permissions)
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
    /// Benutzer mit Lese-, Änderungs- und Löschrecht auf die Maske «Agenturmitarbeiter», aber ohne
    /// das Kennzeichen «Administrator»: «Aktiv» schaltet er nicht.
    /// </summary>
    public static AgencyEmployeeTestUser Editor() =>
        new(AgencyEmployeePermissions.View, AgencyEmployeePermissions.Edit, AgencyEmployeePermissions.Delete);

    /// <summary>Wie <see cref="Editor"/>, zusätzlich Administrator.</summary>
    public static AgencyEmployeeTestUser Administrator() =>
        new(
            AgencyEmployeePermissions.View,
            AgencyEmployeePermissions.Edit,
            AgencyEmployeePermissions.Delete,
            AdministratorPermission.Key);

    /// <summary>Benutzer, der die Maske nur lesen darf.</summary>
    public static AgencyEmployeeTestUser Reader() => new(AgencyEmployeePermissions.View);

    /// <summary>Angemeldeter Benutzer ohne jedes Recht auf die Maske.</summary>
    public static AgencyEmployeeTestUser SignedInOnly() => new();

    /// <summary>Kein angemeldeter Benutzer.</summary>
    public static AgencyEmployeeTestUser Anonymous() => new() { IsAuthenticated = false };
}

/// <summary>Repository der Zeiträume im Arbeitsspeicher.</summary>
internal sealed class InMemoryAgencyEmployeePeriodRepository : IAgencyEmployeePeriodRepository
{
    private readonly List<AgencyEmployeePeriod> _items = [];

    public IReadOnlyList<AgencyEmployeePeriod> All => _items;

    public List<AgencyEmployeePeriod> Removed { get; } = [];

    public int Updates { get; private set; }

    public Task<AgencyEmployeePeriod?> GetByIdAsync(AgencyEmployeePeriodId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(period => period.Id == id));

    public Task AddAsync(AgencyEmployeePeriod entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(AgencyEmployeePeriod entity) => Updates++;

    public void Remove(AgencyEmployeePeriod entity)
    {
        _items.Remove(entity);
        Removed.Add(entity);
    }

    public Task<bool> ExistsAsync(AgencyEmployeePeriodId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(period => period.Id == id));

    public Task<IReadOnlyList<AgencyEmployeePeriod>> ListForEmployeeAsync(
        AgencyEmployeeId agencyEmployeeId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<AgencyEmployeePeriod>>(
            _items.Where(period => period.AgencyEmployeeId == agencyEmployeeId).OrderByDescending(period => period.DateFrom).ToList());

    public Task<IReadOnlyList<AgencyEmployeePeriod>> ListOverlappingAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<AgencyEmployeePeriod>>(
            _items.Where(period => period.Overlaps(from, to)).OrderBy(period => period.DateFrom).ToList());
}

/// <summary>Repository im Arbeitsspeicher. Es zählt, was die Handler damit tun.</summary>
/// <param name="periods">
/// Die Zeiträume, nach denen <see cref="ListAvailableOnAsync"/> sucht, wie die Unterabfrage des
/// echten Repositorys.
/// </param>
internal sealed class InMemoryAgencyEmployeeRepository(InMemoryAgencyEmployeePeriodRepository? periods = null)
    : IAgencyEmployeeRepository
{
    private readonly List<AgencyEmployee> _items = [];

    public IReadOnlyList<AgencyEmployee> All => _items;

    public List<AgencyEmployee> Removed { get; } = [];

    public int Updates { get; private set; }

    /// <summary>Alle je vergebenen Nummern, auch die gelöschter Mitarbeiter (für die gemeinsame Nummernfolge).</summary>
    public IEnumerable<int> Numbers => _items.Concat(Removed).Select(employee => employee.EmployeeNumber);

    public Task<AgencyEmployee?> GetByIdAsync(AgencyEmployeeId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(employee => employee.Id == id));

    public Task AddAsync(AgencyEmployee entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(AgencyEmployee entity) => Updates++;

    public void Remove(AgencyEmployee entity)
    {
        _items.Remove(entity);
        Removed.Add(entity);
    }

    public Task<bool> ExistsAsync(AgencyEmployeeId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(employee => employee.Id == id));

    public Task<IReadOnlyList<AgencyEmployee>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<AgencyEmployee>>(_items.ToList());

    public Task<IReadOnlyList<AgencyEmployee>> ListAvailableOnAsync(DateOnly day, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<AgencyEmployee>>(
            _items
                .Where(employee => periods is not null
                    && periods.All.Any(period => period.AgencyEmployeeId == employee.Id && period.Covers(day)))
                .ToList());

    public Task<int> CountForAgencyAsync(AgencyId agencyId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Count(employee => employee.AgencyId == agencyId));
}

/// <summary>Beispieldaten der Tests.</summary>
internal static class AgencyEmployeeSamples
{
    public static readonly Guid Zurich = Guid.Parse("11111111-1111-7111-8111-111111111111");
    public static readonly Guid Basel = Guid.Parse("22222222-2222-7222-8222-222222222222");
    public static readonly Guid Switzerland = Guid.Parse("33333333-3333-7333-8333-333333333333");

    public static AgencyEmployeeDetails Details(
        string? name = "Muster Max",
        Guid? agencyId = null,
        Guid? functionId = null,
        Guid? departmentId = null,
        bool isActive = true,
        string? agencyName = "Temporär AG") =>
        new(
            agencyId,
            agencyName,
            name,
            "Bahnhofstrasse 1",
            "8000",
            "Zürich",
            Switzerland,
            "044 111 11 11",
            "044 111 11 12",
            "Nur vormittags.",
            functionId,
            3,
            isActive,
            false,
            departmentId ?? Zurich);

    public static AgencyEmployeeInput Input(
        string name = "Muster Max",
        Guid? agencyId = null,
        Guid? functionId = null,
        Guid? departmentId = null,
        bool isActive = true) =>
        new(
            name,
            agencyId,
            "Temporär AG",
            "Bahnhofstrasse 1",
            "8000",
            "Zürich",
            Switzerland,
            "044 111 11 11",
            "044 111 11 12",
            "Nur vormittags.",
            functionId,
            3,
            isActive,
            false,
            departmentId ?? Zurich);

    public static DateOnly Day(int day) => new(2026, 3, day);

    /// <summary>Name der verletzten Geschäftsregel eines Fehlers.</summary>
    public static string RuleOf(FluentResults.IError error) =>
        (string)error.Metadata[BusinessRuleError.RuleMetadataKey];
}
