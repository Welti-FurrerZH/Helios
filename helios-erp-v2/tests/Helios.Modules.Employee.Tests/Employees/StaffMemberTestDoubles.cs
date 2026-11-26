using Helios.Modules.Employee.Application.Employees;
using Helios.Modules.Employee.Domain.Employees;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Employee.Tests.Employees;

/// <summary>Benutzer mit genau den angegebenen Berechtigungen; angemeldet, ausser es ist anders verlangt.</summary>
internal sealed class StaffTestUser : ICurrentUser
{
    private readonly HashSet<string> _permissions;

    public StaffTestUser(params string[] permissions)
    {
        _permissions = new HashSet<string>(permissions, StringComparer.Ordinal);
    }

    public UserId? Id => null;

    public string? UserName => "anna";

    public TenantId? TenantId => null;

    public bool IsAuthenticated { get; init; } = true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);

    /// <summary>Benutzer mit Lese-, Änderungs- und Löschrecht auf die Maske «Mitarbeiter».</summary>
    public static StaffTestUser Editor() =>
        new(StaffMemberPermissions.View, StaffMemberPermissions.Edit, StaffMemberPermissions.Delete);

    /// <summary>Wie <see cref="Editor"/>, zusätzlich mit dem Kennzeichen «Administrator».</summary>
    public static StaffTestUser Administrator() =>
        new(StaffMemberPermissions.View, StaffMemberPermissions.Edit, StaffMemberPermissions.Delete, StaffMemberPermissions.Administrator);

    /// <summary>Wie <see cref="Reader"/>, zusätzlich mit dem Kennzeichen «Administrator».</summary>
    public static StaffTestUser ReadingAdministrator() => new(StaffMemberPermissions.View, StaffMemberPermissions.Administrator);

    /// <summary>Angemeldeter Administrator ohne jedes Recht auf die Maske.</summary>
    public static StaffTestUser SignedInAdministrator() => new(StaffMemberPermissions.Administrator);

    /// <summary>Benutzer, der die Maske nur lesen darf.</summary>
    public static StaffTestUser Reader() => new(StaffMemberPermissions.View);

    /// <summary>Angemeldeter Benutzer ohne jedes Recht auf die Maske.</summary>
    public static StaffTestUser SignedInOnly() => new();

    /// <summary>Kein angemeldeter Benutzer.</summary>
    public static StaffTestUser Anonymous() => new() { IsAuthenticated = false };
}

/// <summary>Repository der Mitarbeiter im Arbeitsspeicher. Es zählt, was die Handler damit tun.</summary>
internal sealed class InMemoryStaffMemberRepository : IStaffMemberRepository
{
    private readonly List<StaffMember> _items = [];

    public IReadOnlyList<StaffMember> All => _items;

    public List<StaffMember> Removed { get; } = [];

    public int Updates { get; private set; }

    public Task<StaffMember?> GetByIdAsync(StaffMemberId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(member => member.Id == id));

    public Task AddAsync(StaffMember entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(StaffMember entity) => Updates++;

    public void Remove(StaffMember entity)
    {
        _items.Remove(entity);
        Removed.Add(entity);
    }

    public Task<bool> ExistsAsync(StaffMemberId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(member => member.Id == id));

    public Task<IReadOnlyList<StaffMember>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<StaffMember>>(_items.ToList());
}

/// <summary>Repository der Absenzen im Arbeitsspeicher.</summary>
internal sealed class InMemoryStaffLeaveRepository : IStaffLeaveRepository
{
    private readonly List<StaffLeave> _items = [];

    public IReadOnlyList<StaffLeave> All => _items;

    public List<StaffLeave> Removed { get; } = [];

    public int Updates { get; private set; }

    public Task<StaffLeave?> GetByIdAsync(StaffLeaveId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(leave => leave.Id == id));

    public Task AddAsync(StaffLeave entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(StaffLeave entity) => Updates++;

    public void Remove(StaffLeave entity)
    {
        _items.Remove(entity);
        Removed.Add(entity);
    }

    public Task<bool> ExistsAsync(StaffLeaveId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(leave => leave.Id == id));

    public Task<IReadOnlyList<StaffLeave>> ListForStaffMemberAsync(
        StaffMemberId staffMemberId,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<StaffLeave>>(
            _items.Where(leave => leave.StaffMemberId == staffMemberId && leave.Date >= from && leave.Date <= to).ToList());

    public Task<IReadOnlyList<StaffLeave>> ListInRangeAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<StaffLeave>>(
            _items.Where(leave => leave.Date >= from && leave.Date <= to).ToList());
}
