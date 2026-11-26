using Helios.Modules.SystemAdmin.Application.Replacements;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Domain.Replacements;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence.Replacements;

/// <summary>
/// Datenzugriff der Maske «Benutzer Stellvertreter / Gruppenleiter».
/// </summary>
/// <remarks>
/// <para>
/// Stellvertretungen und Firmenzuordnungen gehören zu einer Firma. Der Abfragefilter des
/// Kontexts beschränkt sie auf die Firma der laufenden Anfrage und blendet logisch gelöschte
/// Zeilen aus; Benutzer stehen über den Firmen, für sie gilt nur der Löschfilter.
/// </para>
/// <para>
/// Die Abfragen mit Benutzernamen schalten die Filter aus, weil sie auch gelöschte Benutzer
/// zeigen (deren Einträge sich entfernen lassen müssen), und nennen Firma und
/// Lösch-Markierung ausdrücklich. <c>IgnoreQueryFilters</c> gilt immer für die ganze Abfrage,
/// auch für verbundene Tabellen und Unterabfragen.
/// </para>
/// </remarks>
internal sealed class ReplacementRepository(
    SystemAdminDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IReplacementRepository
{
    public async Task<IReadOnlyList<ReplacementUserRow>> ListUsersAsync(CancellationToken cancellationToken)
    {
        var memberships = ActiveMemberships();
        var replacements = ActiveReplacements();

        return await UserRows(
                context.Users
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(user =>
                        (!user.IsDeleted && memberships.Any(membership => membership.UserId == user.Id))
                        || replacements.Any(replacement => replacement.UserId == user.Id)))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<ReplacementUserRow?> FindUserAsync(UserId userId, CancellationToken cancellationToken) =>
        UserRows(
                context.Users
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(user => user.Id == userId))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<ReplacementRow>> ListForUserAsync(UserId userId, CancellationToken cancellationToken) =>
        await Rows(ActiveReplacements().Where(replacement => replacement.UserId == userId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<ReplacementRow?> FindRowAsync(UserReplacementId id, CancellationToken cancellationToken) =>
        Rows(ActiveReplacements().Where(replacement => replacement.Id == id))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<UserReplacement?> GetByIdAsync(UserReplacementId id, CancellationToken cancellationToken) =>
        context.Set<UserReplacement>()
            .AsTracking()
            .FirstOrDefaultAsync(replacement => replacement.Id == id, cancellationToken);

    public Task<bool> ExistsAsync(UserId userId, UserId representedUserId, CancellationToken cancellationToken) =>
        context.Set<UserReplacement>()
            .AnyAsync(
                replacement => replacement.UserId == userId && replacement.RepresentedUserId == representedUserId,
                cancellationToken);

    public async Task AddAsync(UserReplacement replacement, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(replacement);

        // Die Firma setzt der Speicher-Interceptor aus der laufenden Anfrage.
        await context.Set<UserReplacement>().AddAsync(replacement, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(UserReplacement replacement)
    {
        ArgumentNullException.ThrowIfNull(replacement);

        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        replacement.MarkDeleted(clock.UtcNow, actor);
    }

    public async Task<IReadOnlyList<UserId>> ListRepresentedUserIdsAsync(UserId userId, CancellationToken cancellationToken) =>
        await context.Set<UserReplacement>()
            .AsNoTracking()
            .Where(replacement => replacement.UserId == userId)
            .Select(replacement => replacement.RepresentedUserId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<UserId>> ListRepresentingUserIdsAsync(UserId representedUserId, CancellationToken cancellationToken) =>
        await context.Set<UserReplacement>()
            .AsNoTracking()
            .Where(replacement => replacement.RepresentedUserId == representedUserId)
            .Select(replacement => replacement.UserId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <summary>Nicht gelöschte Stellvertretungen dieser Firma, ohne Abfragefilter formuliert.</summary>
    private IQueryable<UserReplacement> ActiveReplacements()
    {
        var tenantId = context.CurrentTenantId;
        return context.Set<UserReplacement>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(replacement => !replacement.IsDeleted && replacement.TenantId == tenantId);
    }

    /// <summary>Nicht gelöschte Firmenzuordnungen dieser Firma, ohne Abfragefilter formuliert.</summary>
    private IQueryable<Membership> ActiveMemberships()
    {
        var tenantId = context.CurrentTenantId;
        return context.Memberships
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(membership => !membership.IsDeleted && membership.TenantId == tenantId);
    }

    /// <summary>Benutzer mit ihrem Stand in dieser Firma. Die Quelle muss die Abfragefilter bereits ausgeschaltet haben.</summary>
    private IQueryable<ReplacementUserRow> UserRows(IQueryable<User> users)
    {
        var memberships = ActiveMemberships();
        var replacements = ActiveReplacements();

        return users.Select(user => new ReplacementUserRow(
            user.Id,
            user.UserName,
            user.FirstName,
            user.LastName,
            user.IsLocked,
            user.IsDeleted,
            memberships.Any(membership => membership.UserId == user.Id),
            replacements.Count(replacement => replacement.UserId == user.Id)));
    }

    /// <summary>
    /// Stellvertretungen mit den Angaben des vertretenen Benutzers. Der Fremdschlüssel stellt
    /// sicher, dass es den Benutzer gibt; gelöscht sein darf er.
    /// </summary>
    private IQueryable<ReplacementRow> Rows(IQueryable<UserReplacement> replacements)
    {
        var memberships = ActiveMemberships();

        return
            from replacement in replacements
            join user in context.Users on replacement.RepresentedUserId equals user.Id
            select new ReplacementRow(
                replacement.Id,
                replacement.UserId,
                replacement.RepresentedUserId,
                user.UserName,
                user.FirstName,
                user.LastName,
                user.IsLocked,
                user.IsDeleted,
                memberships.Any(membership => membership.UserId == user.Id));
    }
}
