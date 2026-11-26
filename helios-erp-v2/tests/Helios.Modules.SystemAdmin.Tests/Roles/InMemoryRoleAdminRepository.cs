using Helios.Modules.SystemAdmin.Application.Roles;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Roles;

/// <summary>
/// Datenzugriff der Maske «Rolle» im Speicher. Verhält sich wie der echte Speicher: sichtbar
/// ist nur, was zur Firma der Anfrage gehört und nicht gelöscht ist; eine neue Rolle erhält
/// beim Hinzufügen die Firma der Anfrage; Löschen markiert die Zeile nur.
/// </summary>
internal sealed class InMemoryRoleAdminRepository(TenantId company, IDateTimeProvider clock) : IRoleAdminRepository
{
    /// <summary>Name, den der Speicher beim Löschen einträgt (Anmeldename von <c>StubCurrentUser</c>).</summary>
    public const string Actor = "a.admin";

    /// <summary>Alle Zeilen der Tabelle, auch gelöschte und solche anderer Firmen.</summary>
    public List<Role> Rows { get; } = [];

    /// <summary>Alle Firmenzuordnungen, auch gelöschte und solche anderer Firmen.</summary>
    public List<Membership> Memberships { get; } = [];

    /// <summary>Anzahl der Aufrufe von <see cref="Update"/>.</summary>
    public int Updates { get; private set; }

    private IEnumerable<Role> VisibleRoles =>
        Rows.Where(role => !role.IsDeleted && role.TenantId == company.Value);

    private IEnumerable<Membership> VisibleMemberships =>
        Memberships.Where(membership => !membership.IsDeleted && membership.TenantId == company.Value);

    /// <summary>Legt eine Rolle unmittelbar in der Tabelle ab; ohne Angabe in der Firma der Anfrage.</summary>
    public Role Seed(string name, string? description = null, TenantId? inCompany = null)
    {
        var role = Role.Create(RoleId.New(), name, description);
        role.SetTenant(inCompany ?? company);
        Rows.Add(role);
        return role;
    }

    /// <summary>Ordnet der Rolle einen Benutzer zu (in der Firma der Rolle); ohne Angabe einen neuen.</summary>
    public Membership AddMember(Role role, UserId? userId = null)
    {
        var membership = Membership.Create(MembershipId.New(), userId ?? UserId.New(), role.Id, isAdministrator: false);
        membership.SetTenant(role.TenantId);
        Memberships.Add(membership);
        return membership;
    }

    public Task<IReadOnlyList<RoleSummary>> ListAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<RoleSummary> result =
        [
            .. VisibleRoles.Select(role => new RoleSummary(
                role.Id,
                role.Name,
                role.Description,
                VisibleMemberships.Count(membership => membership.RoleId == role.Id),
                role.Version)),
        ];
        return Task.FromResult(result);
    }

    public Task<Role?> GetByIdAsync(RoleId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(VisibleRoles.FirstOrDefault(role => role.Id == id));

    public Task<int> CountMembersAsync(RoleId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(VisibleMemberships.Count(membership => membership.RoleId == id));

    public Task<RoleId?> FindRoleOfUserAsync(UserId userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(VisibleMemberships.FirstOrDefault(membership => membership.UserId == userId)?.RoleId);

    public Task AddAsync(Role role, CancellationToken cancellationToken = default)
    {
        // Wie der Speicher-Interceptor: eine neue Zeile erhält die Firma der Anfrage.
        if (role.TenantId == Guid.Empty)
        {
            role.SetTenant(company);
        }

        Rows.Add(role);
        return Task.CompletedTask;
    }

    public void Update(Role role) => Updates++;

    public void Remove(Role role) => role.MarkDeleted(clock.UtcNow, Actor);
}
