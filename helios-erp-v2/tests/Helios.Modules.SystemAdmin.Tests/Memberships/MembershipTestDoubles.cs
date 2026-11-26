using Helios.Modules.SystemAdmin.Application.Memberships;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Memberships;

/// <summary>
/// Datenzugriff der Maske «Firmenbenutzer» im Speicher. Verhält sich wie der echte: Zuordnungen,
/// Rollen und Bereiche gehören zu einer Firma und sind nur für die eigene Firma sichtbar, logisch
/// gelöschte Zeilen gelten als nicht vorhanden, Benutzer stehen über den Firmen.
/// </summary>
internal sealed class InMemoryMembershipAdminRepository(TenantId company) : IMembershipAdminRepository
{
    public static readonly DateTimeOffset RemovedAt = new(2026, 11, 11, 10, 0, 0, TimeSpan.Zero);

    public const string RemovedBy = "test";

    public List<User> Users { get; } = [];

    public List<Role> Roles { get; } = [];

    public List<Membership> Memberships { get; } = [];

    public List<Department> Departments { get; } = [];

    /// <summary>Anzahl der Aufrufe von <see cref="DepartmentExistsAsync"/>.</summary>
    public int DepartmentChecks { get; private set; }

    /// <summary>Über <see cref="Remove"/> gelöschte Zuordnungen.</summary>
    public List<Membership> Removed { get; } = [];

    /// <summary>Zuordnungen der eigenen Firma, die nicht gelöscht sind.</summary>
    public IEnumerable<Membership> Active =>
        Memberships.Where(membership => !membership.IsDeleted && membership.TenantId == company.Value);

    public Task<IReadOnlyList<MembershipRow>> ListAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<MembershipRow> rows = [.. Active.Select(ToRow)];
        return Task.FromResult(rows);
    }

    public Task<MembershipRow?> FindRowAsync(MembershipId id, CancellationToken cancellationToken)
    {
        var membership = Active.FirstOrDefault(entry => entry.Id == id);
        return Task.FromResult(membership is null ? null : ToRow(membership));
    }

    public Task<Membership?> GetByIdAsync(MembershipId id, CancellationToken cancellationToken) =>
        Task.FromResult(Active.FirstOrDefault(membership => membership.Id == id));

    public Task AddAsync(Membership membership, CancellationToken cancellationToken)
    {
        // Wie der Speicher-Interceptor: eine neue Zeile gehört zur Firma der Anfrage.
        if (membership.TenantId == Guid.Empty)
        {
            membership.SetTenant(company);
        }

        Memberships.Add(membership);
        return Task.CompletedTask;
    }

    public void Remove(Membership membership)
    {
        membership.MarkDeleted(RemovedAt, RemovedBy);
        Removed.Add(membership);
    }

    public Task<bool> UserExistsAsync(UserId userId, CancellationToken cancellationToken) =>
        Task.FromResult(Users.Any(user => !user.IsDeleted && user.Id == userId));

    public Task<bool> HasMembershipInThisCompanyAsync(UserId userId, CancellationToken cancellationToken) =>
        Task.FromResult(Active.Any(membership => membership.UserId == userId));

    public Task<bool> HasMembershipInOtherCompanyAsync(UserId userId, CancellationToken cancellationToken) =>
        Task.FromResult(Memberships.Any(membership =>
            !membership.IsDeleted && membership.TenantId != company.Value && membership.UserId == userId));

    public Task<bool> RoleExistsAsync(RoleId roleId, CancellationToken cancellationToken) =>
        Task.FromResult(Roles.Any(role => !role.IsDeleted && role.TenantId == company.Value && role.Id == roleId));

    public Task<bool> DepartmentExistsAsync(DepartmentId departmentId, CancellationToken cancellationToken)
    {
        DepartmentChecks++;
        return Task.FromResult(Departments.Any(department =>
            !department.IsDeleted && department.TenantId == company.Value && department.Id == departmentId));
    }

    public Task<IReadOnlyList<AssignableUserRow>> ListAssignableUsersAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<AssignableUserRow> rows =
        [
            .. Users
                .Where(user => !user.IsDeleted
                    && !Memberships.Any(membership => !membership.IsDeleted && membership.UserId == user.Id))
                .Select(user => new AssignableUserRow(user.Id, user.UserName, user.FirstName, user.LastName, user.IsLocked)),
        ];
        return Task.FromResult(rows);
    }

    public Task<IReadOnlyList<RoleOptionRow>> ListRolesAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<RoleOptionRow> rows =
        [
            .. Roles
                .Where(role => !role.IsDeleted && role.TenantId == company.Value)
                .Select(role => new RoleOptionRow(role.Id, role.Name)),
        ];
        return Task.FromResult(rows);
    }

    /// <summary>Wie die Abfrage der Liste: Benutzer, Rolle und Bereich werden auch gefunden, wenn sie gelöscht sind.</summary>
    private MembershipRow ToRow(Membership membership)
    {
        var user = Users.Single(entry => entry.Id == membership.UserId);
        var role = Roles.Single(entry => entry.Id == membership.RoleId);
        var department = membership.DepartmentId is { } departmentId
            ? Departments.SingleOrDefault(entry => entry.TenantId == company.Value && entry.Id == departmentId)
            : null;
        return new MembershipRow(
            membership.Id,
            membership.UserId,
            user.UserName,
            user.FirstName,
            user.LastName,
            user.IsLocked,
            user.IsDeleted,
            membership.RoleId,
            role.Name,
            membership.IsAdministrator,
            membership.Printer1,
            membership.Printer2,
            membership.Printer3,
            membership.Version,
            membership.DepartmentId)
        {
            Department = department is null
                ? null
                : new MembershipDepartmentRow(
                    department.Id,
                    department.Number,
                    department.Abbreviation,
                    department.Name,
                    department.IsDeleted),
        };
    }
}

/// <summary>Angemeldeter Benutzer mit vorgegebener Id, Firma und frei wählbaren Berechtigungen.</summary>
internal sealed class MembershipTestUser(TenantId? tenantId, UserId id, params string[] permissions) : ICurrentUser
{
    private readonly HashSet<string> _permissions = new(permissions, StringComparer.Ordinal);

    public UserId? Id => id;

    public string? UserName => "a.admin";

    public TenantId? TenantId => tenantId;

    public bool IsAuthenticated => true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);
}
