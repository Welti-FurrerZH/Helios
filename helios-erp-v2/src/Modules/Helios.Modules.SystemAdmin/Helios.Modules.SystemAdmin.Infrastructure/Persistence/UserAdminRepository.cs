using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence;

/// <summary>
/// Datenzugriff der Maske «Benutzer».
/// </summary>
/// <remarks>
/// <para>
/// Benutzer stehen über den Firmen; für sie gilt nur der Löschfilter des Modells.
/// Zuordnungen gehören zu einer Firma und sind durch den Abfragefilter auf die Firma der
/// Anfrage beschränkt. Ob ein Benutzer auch einer anderen Firma angehört, lässt sich nur
/// über alle Firmen hinweg beantworten: die Abfragen auf Zuordnungen schalten die Filter
/// deshalb aus und nennen die Lösch-Markierung ausdrücklich. Gelesen werden dabei nur
/// Benutzer, Firma und das Kennzeichen «Administrator», nie die ganze Zuordnung.
/// </para>
/// <para>
/// Die Sichtbarkeit wird im Speicher bestimmt (<see cref="UserCompanyScope.From"/>): zwei
/// einfache Abfragen statt einer verschachtelten. Bei rund 700 Benutzern und ebenso vielen
/// Zuordnungen ist das unerheblich.
/// </para>
/// </remarks>
internal sealed class UserAdminRepository(
    SystemAdminDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IUserAdminRepository
{
    public async Task<IReadOnlyList<UserAdminRow>> ListAsync(TenantId companyId, CancellationToken cancellationToken)
    {
        var users = await context.Users
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var memberships = await context.Memberships
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(membership => !membership.IsDeleted)
            .Select(membership => new { membership.UserId, membership.TenantId, membership.IsAdministrator })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var byUser = memberships.ToLookup(
            membership => membership.UserId,
            membership => (membership.TenantId, membership.IsAdministrator));

        var rows = new List<UserAdminRow>(users.Count);
        foreach (var user in users)
        {
            var scope = UserCompanyScope.From(companyId, byUser[user.Id]);
            if (scope.IsVisible)
            {
                rows.Add(new UserAdminRow(user, scope));
            }
        }

        return rows;
    }

    /// <summary>
    /// Eine Abfrage: die Benutzer verbunden mit ihrer nicht gelöschten Zuordnung zu dieser Firma
    /// (je Benutzer und Firma höchstens eine, gesichert durch einen eindeutigen Index).
    /// </summary>
    public async Task<IReadOnlyList<UserOptionRow>> ListOptionRowsAsync(TenantId companyId, bool includeDeleted, CancellationToken cancellationToken)
    {
        // Die Filter des Modells gelten für die ganze Abfrage oder gar nicht; Löschmarken und
        // Firma stehen deshalb ausdrücklich da.
        var tenantId = companyId.Value;
        IQueryable<User> users = context.Users.IgnoreQueryFilters().AsNoTracking();
        if (!includeDeleted)
        {
            users = users.Where(user => !user.IsDeleted);
        }

        var rows = await users
            .Join(
                context.Memberships.Where(membership => !membership.IsDeleted && membership.TenantId == tenantId),
                user => user.Id,
                membership => membership.UserId,
                (user, membership) => new { User = user, membership.DepartmentId })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. rows.DistinctBy(row => row.User.Id).Select(row => new UserOptionRow(row.User, true, row.DepartmentId))];
    }

    /// <summary>
    /// Eine Abfrage: die Benutzer, auch gelöschte, jeweils mit ihrer nicht gelöschten Zuordnung
    /// zu dieser Firma, sofern es eine gibt (linker Verbund).
    /// </summary>
    public async Task<IReadOnlyList<UserOptionRow>> ListOptionRowsByIdsAsync(
        IReadOnlyCollection<UserId> ids,
        TenantId companyId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return [];
        }

        var tenantId = companyId.Value;
        var wanted = ids.Distinct().ToList();
        var rows = await (
                from user in context.Users.IgnoreQueryFilters().AsNoTracking()
                where wanted.Contains(user.Id)
                join membership in context.Memberships.Where(candidate => !candidate.IsDeleted && candidate.TenantId == tenantId)
                    on user.Id equals membership.UserId into memberships
                from membership in memberships.DefaultIfEmpty()
                select new
                {
                    User = user,
                    IsCompanyMember = membership != null,
                    DepartmentId = membership != null ? membership.DepartmentId : null,
                })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. rows.DistinctBy(row => row.User.Id).Select(row => new UserOptionRow(row.User, row.IsCompanyMember, row.DepartmentId))];
    }

    /// <summary>
    /// Der Benutzer wird von EF Core verfolgt; geänderte Felder erkennt es beim Speichern selbst.
    /// </summary>
    public async Task<UserAdminRow?> FindAsync(UserId id, TenantId companyId, CancellationToken cancellationToken)
    {
        var user = await context.Users
            .AsTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
            .ConfigureAwait(false);
        if (user is null)
        {
            return null;
        }

        var memberships = await context.Memberships
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(membership => !membership.IsDeleted && membership.UserId == id)
            .Select(membership => new { membership.TenantId, membership.IsAdministrator })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var scope = UserCompanyScope.From(
            companyId,
            memberships.Select(membership => (membership.TenantId, membership.IsAdministrator)));

        return scope.IsVisible ? new UserAdminRow(user, scope) : null;
    }

    public Task<bool> IsUserNameTakenAsync(string normalizedUserName, UserId? except, CancellationToken cancellationToken)
    {
        if (except is not { } exceptId)
        {
            return context.Users.AnyAsync(user => user.NormalizedUserName == normalizedUserName, cancellationToken);
        }

        return context.Users.AnyAsync(
            user => user.NormalizedUserName == normalizedUserName && !(user.Id == exceptId),
            cancellationToken);
    }

    public async Task AddAsync(User user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        await context.Users.AddAsync(user, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(User user)
    {
        ArgumentNullException.ThrowIfNull(user);

        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        user.MarkDeleted(clock.UtcNow, actor);
    }

    public async Task<IReadOnlyList<Session>> ListOpenSessionsAsync(UserId userId, CancellationToken cancellationToken) =>
        await context.Sessions
            .AsTracking()
            .Where(session => session.UserId == userId && session.EndedAt == null)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}
