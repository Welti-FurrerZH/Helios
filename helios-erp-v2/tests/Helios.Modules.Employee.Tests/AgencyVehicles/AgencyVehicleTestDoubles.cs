using Helios.Modules.Employee.Application.AgencyResources;
using Helios.Modules.Employee.Application.AgencyVehicles;
using Helios.Modules.Employee.Domain.AgencyResources;
using Helios.Modules.Employee.Domain.AgencyVehicles;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Employee.Tests.AgencyVehicles;

/// <summary>Benutzer mit genau den angegebenen Berechtigungen; angemeldet, ausser es ist anders verlangt.</summary>
internal sealed class AgencyVehicleTestUser : ICurrentUser
{
    private readonly HashSet<string> _permissions;

    public AgencyVehicleTestUser(params string[] permissions)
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
    /// Benutzer mit Lese-, Änderungs- und Löschrecht auf die Maske «Agenturfahrzeug», aber ohne das
    /// Kennzeichen «Administrator»: «Aktiv» schaltet er nicht.
    /// </summary>
    public static AgencyVehicleTestUser Editor() =>
        new(AgencyVehiclePermissions.View, AgencyVehiclePermissions.Edit, AgencyVehiclePermissions.Delete);

    /// <summary>Wie <see cref="Editor"/>, zusätzlich Administrator.</summary>
    public static AgencyVehicleTestUser Administrator() =>
        new(
            AgencyVehiclePermissions.View,
            AgencyVehiclePermissions.Edit,
            AgencyVehiclePermissions.Delete,
            AdministratorPermission.Key);

    /// <summary>Benutzer, der die Maske nur lesen darf.</summary>
    public static AgencyVehicleTestUser Reader() => new(AgencyVehiclePermissions.View);

    /// <summary>Angemeldeter Benutzer ohne jedes Recht auf die Maske.</summary>
    public static AgencyVehicleTestUser SignedInOnly() => new();

    /// <summary>Kein angemeldeter Benutzer.</summary>
    public static AgencyVehicleTestUser Anonymous() => new() { IsAuthenticated = false };
}

/// <summary>Repository im Arbeitsspeicher. Es zählt, was die Handler damit tun.</summary>
internal sealed class InMemoryAgencyVehicleRepository : IAgencyVehicleRepository
{
    private readonly List<AgencyVehicle> _items = [];

    public IReadOnlyList<AgencyVehicle> All => _items;

    public List<AgencyVehicle> Removed { get; } = [];

    public int Updates { get; private set; }

    public Task<AgencyVehicle?> GetByIdAsync(AgencyVehicleId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(vehicle => vehicle.Id == id));

    public Task AddAsync(AgencyVehicle entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(AgencyVehicle entity) => Updates++;

    public void Remove(AgencyVehicle entity)
    {
        _items.Remove(entity);
        Removed.Add(entity);
    }

    public Task<bool> ExistsAsync(AgencyVehicleId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(vehicle => vehicle.Id == id));

    public Task<IReadOnlyList<AgencyVehicle>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<AgencyVehicle>>(_items.ToList());

    /// <summary>Alle je vergebenen Nummern, auch die gelöschter Fahrzeuge (für die gemeinsame Nummernfolge).</summary>
    public IEnumerable<int> Numbers => _items.Concat(Removed).Select(vehicle => vehicle.Number);
}

/// <summary>
/// Die gemeinsame Nummernfolge der Agenturmitarbeiter und Agenturfahrzeuge im Arbeitsspeicher.
/// Sie rechnet wie die Anweisung der Datenbank: das Grössere aus «Zähler + 1» und «höchste Nummer
/// aller Tabellen + 1», mindestens 8000001.
/// </summary>
/// <param name="tables">Je Tabelle alle je vergebenen Nummern, auch die gelöschter Zeilen.</param>
internal sealed class InMemoryAgencyResourceNumbers(params Func<IEnumerable<int>>[] tables) : IAgencyResourceNumberAllocator
{
    private int _last;

    /// <summary>So oft wurde eine Nummer geholt.</summary>
    public int Calls { get; private set; }

    public Task<int> NextAsync(CancellationToken cancellationToken = default)
    {
        Calls++;
        var highest = tables.SelectMany(table => table()).DefaultIfEmpty(0).Max();
        _last = Math.Max(_last + 1, AgencyResourceNumbers.Next(highest));
        return Task.FromResult(_last);
    }
}

/// <summary>Repository der Zeiträume im Arbeitsspeicher.</summary>
internal sealed class InMemoryAgencyVehiclePeriodRepository : IAgencyVehiclePeriodRepository
{
    private readonly List<AgencyVehiclePeriod> _items = [];

    public IReadOnlyList<AgencyVehiclePeriod> All => _items;

    public List<AgencyVehiclePeriod> Removed { get; } = [];

    public int Updates { get; private set; }

    public Task<AgencyVehiclePeriod?> GetByIdAsync(AgencyVehiclePeriodId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(period => period.Id == id));

    public Task AddAsync(AgencyVehiclePeriod entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(AgencyVehiclePeriod entity) => Updates++;

    public void Remove(AgencyVehiclePeriod entity)
    {
        _items.Remove(entity);
        Removed.Add(entity);
    }

    public Task<bool> ExistsAsync(AgencyVehiclePeriodId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(period => period.Id == id));

    public Task<IReadOnlyList<AgencyVehiclePeriod>> ListForVehicleAsync(
        AgencyVehicleId agencyVehicleId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<AgencyVehiclePeriod>>(
            _items.Where(period => period.AgencyVehicleId == agencyVehicleId).OrderByDescending(period => period.DateFrom).ToList());

    public Task<IReadOnlyList<AgencyVehiclePeriod>> ListOverlappingAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<AgencyVehiclePeriod>>(
            _items.Where(period => period.Overlaps(from, to)).OrderBy(period => period.DateFrom).ToList());
}

/// <summary>Beispieldaten der Tests.</summary>
internal static class AgencyVehicleSamples
{
    public static readonly Guid Zurich = Guid.Parse("11111111-1111-7111-8111-111111111111");
    public static readonly Guid Basel = Guid.Parse("22222222-2222-7222-8222-222222222222");

    /// <summary>Nummer eines Werts des Typs 1031 (Führerschein).</summary>
    public const int LicenseC = 3;

    public static AgencyVehicleDetails Details(
        string? name = "Lieferwagen 3.5 t",
        Guid? agencyId = null,
        Guid? functionId = null,
        Guid? departmentId = null,
        bool isActive = true,
        bool isInternal = false) =>
        new(name, agencyId, "Miet AG", functionId, LicenseC, isActive, isInternal, departmentId ?? Zurich);

    public static AgencyVehicleInput Input(
        string name = "Lieferwagen 3.5 t",
        Guid? agencyId = null,
        Guid? functionId = null,
        Guid? departmentId = null,
        bool isActive = true,
        bool isInternal = false,
        int? licenseType = LicenseC) =>
        new(name, agencyId, "Miet AG", functionId, licenseType, isActive, isInternal, departmentId ?? Zurich);

    public static DateOnly Day(int day) => new(2026, 11, day);

    /// <summary>Name der verletzten Geschäftsregel eines Fehlers.</summary>
    public static string RuleOf(FluentResults.IError error) =>
        (string)error.Metadata[BusinessRuleError.RuleMetadataKey];
}
