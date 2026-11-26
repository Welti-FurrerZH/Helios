using Helios.Modules.SystemAdmin.Application.Memberships;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence;

/// <summary>
/// Datenzugriff der Maske «Firmenbenutzer».
/// </summary>
/// <remarks>
/// <para>
/// Zuordnungen und Rollen gehören zu einer Firma. Der Abfragefilter des Kontexts beschränkt
/// sie auf die Firma der laufenden Anfrage und blendet logisch gelöschte Zeilen aus; Benutzer
/// stehen über den Firmen, für sie gilt nur der Löschfilter.
/// </para>
/// <para>
/// Drei Abfragen schalten die Filter aus und nennen Firma und Lösch-Markierung ausdrücklich:
/// die Liste (sie zeigt auch Zuordnungen, deren Benutzer oder Rolle inzwischen gelöscht ist),
/// die Frage nach einer Zuordnung in einer anderen Firma und die Liste der Benutzer ohne
/// jede Zuordnung. <c>IgnoreQueryFilters</c> gilt immer für die ganze Abfrage, auch für
/// verbundene Tabellen und Unterabfragen.
/// </para>
/// </remarks>
internal sealed class MembershipAdminRepository(
    SystemAdminDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IMembershipAdminRepository
{
    public async Task<IReadOnlyList<MembershipRow>> ListAsync(CancellationToken cancellationToken)
    {
        var rows = await Rows(only: null).ToListAsync(cancellationToken).ConfigureAwait(false);
        return await WithDepartmentsAsync(rows, cancellationToken).ConfigureAwait(false);
    }

    public async Task<MembershipRow?> FindRowAsync(MembershipId id, CancellationToken cancellationToken)
    {
        var rows = await Rows(only: id).Take(1).ToListAsync(cancellationToken).ConfigureAwait(false);
        var labelled = await WithDepartmentsAsync(rows, cancellationToken).ConfigureAwait(false);
        return labelled.Count == 0 ? null : labelled[0];
    }

    public Task<Membership?> GetByIdAsync(MembershipId id, CancellationToken cancellationToken) =>
        context.Memberships
            .AsTracking()
            .FirstOrDefaultAsync(membership => membership.Id == id, cancellationToken);

    public async Task AddAsync(Membership membership, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(membership);

        // Die Firma setzt der Speicher-Interceptor aus der laufenden Anfrage.
        await context.Memberships.AddAsync(membership, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(Membership membership)
    {
        ArgumentNullException.ThrowIfNull(membership);

        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        membership.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> UserExistsAsync(UserId userId, CancellationToken cancellationToken) =>
        context.Users.AnyAsync(user => user.Id == userId, cancellationToken);

    public Task<bool> HasMembershipInThisCompanyAsync(UserId userId, CancellationToken cancellationToken) =>
        context.Memberships.AnyAsync(membership => membership.UserId == userId, cancellationToken);

    public Task<bool> HasMembershipInOtherCompanyAsync(UserId userId, CancellationToken cancellationToken)
    {
        var tenantId = context.CurrentTenantId;
        return context.Memberships
            .IgnoreQueryFilters()
            .AnyAsync(
                membership => !membership.IsDeleted && membership.UserId == userId && membership.TenantId != tenantId,
                cancellationToken);
    }

    public Task<bool> RoleExistsAsync(RoleId roleId, CancellationToken cancellationToken) =>
        context.Roles.AnyAsync(role => role.Id == roleId, cancellationToken);

    public Task<bool> DepartmentExistsAsync(DepartmentId departmentId, CancellationToken cancellationToken) =>
        context.Set<Department>().AnyAsync(department => department.Id == departmentId, cancellationToken);

    public async Task<IReadOnlyList<AssignableUserRow>> ListAssignableUsersAsync(CancellationToken cancellationToken)
    {
        // Ohne Filter: die Unterabfrage muss die Zuordnungen aller Firmen sehen. Die
        // Lösch-Markierungen von Benutzer und Zuordnung stehen deshalb ausdrücklich da.
        IQueryable<Membership> memberships = context.Memberships;

        return await context.Users
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(user => !user.IsDeleted
                && !memberships.Any(membership => !membership.IsDeleted && membership.UserId == user.Id))
            .OrderBy(user => user.UserName)
            .Select(user => new AssignableUserRow(user.Id, user.UserName, user.FirstName, user.LastName, user.IsLocked))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<RoleOptionRow>> ListRolesAsync(CancellationToken cancellationToken) =>
        await context.Roles
            .AsNoTracking()
            .OrderBy(role => role.Name)
            .Select(role => new RoleOptionRow(role.Id, role.Name))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <summary>
    /// Zuordnungen dieser Firma mit den Namen von Benutzer und Rolle. Die Fremdschlüssel
    /// stellen sicher, dass es Benutzer und Rolle gibt; gelöscht sein dürfen sie.
    /// </summary>
    private IQueryable<MembershipRow> Rows(MembershipId? only)
    {
        var tenantId = context.CurrentTenantId;

        var memberships = context.Memberships
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(membership => !membership.IsDeleted && membership.TenantId == tenantId);

        if (only is { } id)
        {
            memberships = memberships.Where(membership => membership.Id == id);
        }

        return
            from membership in memberships
            join user in context.Users on membership.UserId equals user.Id
            join role in context.Roles on membership.RoleId equals role.Id
            select new MembershipRow(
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
                membership.DepartmentId);
    }

    /// <summary>
    /// Beschriftet die Zeilen mit ihrem Bereich. Die Bereiche einer Firma sind wenige; sie
    /// werden in einer eigenen, kleinen Abfrage gelesen (nur vier Spalten, ohne Sparten und
    /// Standorte) und im Speicher zugeordnet. Gelöschte Bereiche werden mitgelesen, damit eine
    /// Zuordnung aus Altdaten beschriftet bleibt.
    /// </summary>
    private async Task<IReadOnlyList<MembershipRow>> WithDepartmentsAsync(
        List<MembershipRow> rows,
        CancellationToken cancellationToken)
    {
        if (!rows.Exists(row => row.DepartmentId is not null))
        {
            return rows;
        }

        var tenantId = context.CurrentTenantId;
        var departments = await context.Set<Department>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(department => department.TenantId == tenantId)
            .Select(department => new MembershipDepartmentRow(
                department.Id,
                department.Number,
                department.Abbreviation,
                department.Name,
                department.IsDeleted))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var byId = departments.ToDictionary(department => department.Id);
        return rows.ConvertAll(row =>
            row.DepartmentId is { } departmentId && byId.TryGetValue(departmentId, out var department)
                ? row with { Department = department }
                : row);
    }
}
