using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence;

/// <summary>
/// Datenzugriff der Anmeldung.
/// </summary>
/// <remarks>
/// <para>
/// Die Anmeldung läuft, bevor die Firma der Anfrage feststeht. Abfragen auf firmenbezogene
/// Daten (Rolle, Zuordnung, Bereich) schalten deshalb die Abfragefilter des Kontexts aus und nennen
/// Firma und Lösch-Markierung ausdrücklich. Firma und Benutzer stehen über allen Firmen;
/// für sie genügt der Löschfilter des Modells.
/// </para>
/// <para>
/// Alle gelieferten Objekte werden von EF Core verfolgt: die Anmeldung ändert sie
/// (Fehlversuche, letzte Aktivität, Sitzungsende) und speichert sie anschliessend. Einzige
/// Ausnahme ist der Bereich: von ihm werden nur einzelne Spalten gelesen.
/// </para>
/// </remarks>
internal sealed class IdentityStore(SystemAdminDbContext context) : IIdentityStore
{
    public async Task<IReadOnlyList<Company>> ListLoginCompaniesAsync(CancellationToken cancellationToken) =>
        await context.Companies
            .AsTracking()
            .Where(company => company.IsLoginAllowed)
            .OrderBy(company => company.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<Company?> GetCompanyAsync(TenantId companyId, CancellationToken cancellationToken) =>
        context.Companies
            .AsTracking()
            .FirstOrDefaultAsync(company => company.Id == companyId, cancellationToken);

    public Task<User?> FindUserByNameAsync(string normalizedUserName, CancellationToken cancellationToken) =>
        context.Users
            .AsTracking()
            .FirstOrDefaultAsync(user => user.NormalizedUserName == normalizedUserName, cancellationToken);

    public Task<User?> GetUserAsync(UserId userId, CancellationToken cancellationToken) =>
        context.Users
            .AsTracking()
            .FirstOrDefaultAsync(user => user.Id == userId, cancellationToken);

    public Task ReloadAsync(User user, CancellationToken cancellationToken) =>
        context.Entry(user).ReloadAsync(cancellationToken);

    public async Task<IReadOnlyList<Membership>> ListMembershipsAsync(UserId userId, CancellationToken cancellationToken) =>
        await context.Memberships
            .IgnoreQueryFilters()
            .AsTracking()
            .Where(membership => !membership.IsDeleted && membership.UserId == userId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<Membership?> FindMembershipAsync(UserId userId, TenantId companyId, CancellationToken cancellationToken)
    {
        var tenantId = companyId.Value;
        return context.Memberships
            .IgnoreQueryFilters()
            .AsTracking()
            .FirstOrDefaultAsync(
                membership => !membership.IsDeleted && membership.TenantId == tenantId && membership.UserId == userId,
                cancellationToken);
    }

    public Task<Role?> GetRoleAsync(RoleId roleId, TenantId companyId, CancellationToken cancellationToken)
    {
        var tenantId = companyId.Value;
        return context.Roles
            .IgnoreQueryFilters()
            .Include(role => role.Access)
            .AsTracking()
            .FirstOrDefaultAsync(
                role => !role.IsDeleted && role.TenantId == tenantId && role.Id == roleId,
                cancellationToken);
    }

    /// <summary>
    /// Liest nur die Spalten, die die Sitzung braucht. Die Projektion lädt weder Sparten noch
    /// Standorte mit, obwohl das Modell sie sonst bei jedem Bereich mitlädt.
    /// </summary>
    public async Task<SessionDepartmentData?> FindSessionDepartmentAsync(
        DepartmentId departmentId,
        TenantId companyId,
        CancellationToken cancellationToken)
    {
        var tenantId = companyId.Value;
        var rows = await context.Set<Department>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(department => !department.IsDeleted && department.TenantId == tenantId && department.Id == departmentId)
            .Select(department => new SessionDepartmentData(
                department.Id,
                department.Number,
                department.Abbreviation,
                department.Name,
                department.SavePath))
            .Take(1)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.Count == 0 ? null : rows[0];
    }

    public async Task AddSessionAsync(Session session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        await context.Sessions.AddAsync(session, cancellationToken).ConfigureAwait(false);
    }

    public Task<Session?> FindSessionByTokenHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        context.Sessions
            .AsTracking()
            .FirstOrDefaultAsync(session => session.TokenHash == tokenHash, cancellationToken);

    public Task<Session?> GetSessionAsync(SessionId sessionId, CancellationToken cancellationToken) =>
        context.Sessions
            .AsTracking()
            .FirstOrDefaultAsync(session => session.Id == sessionId, cancellationToken);

    public async Task<IReadOnlyList<Session>> ListOpenSessionsAsync(UserId userId, CancellationToken cancellationToken) =>
        await context.Sessions
            .AsTracking()
            .Where(session => session.UserId == userId && session.EndedAt == null)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        context.SaveChangesAsync(cancellationToken);
}
