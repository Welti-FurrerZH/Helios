using Helios.Modules.SystemAdmin.Application.ApprovalLimits;
using Helios.Modules.SystemAdmin.Domain.ApprovalLimits;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence.ApprovalLimits;

/// <summary>Datenzugriff der Maske «Benutzerautorisierung».</summary>
/// <remarks>
/// <para>
/// Freigabegrenzen, Bereiche und Firmenzuordnungen gehören zu einer Firma. Der Abfragefilter
/// des Kontexts beschränkt sie auf die Firma der laufenden Anfrage und blendet logisch
/// gelöschte Zeilen aus; Benutzer stehen über den Firmen, für sie gilt nur der Löschfilter.
/// </para>
/// <para>
/// Die Abfragen der Liste schalten die Filter aus, weil sie auch gelöschte Benutzer und
/// Bereiche beschriften, und nennen Firma und Lösch-Markierung ausdrücklich.
/// <c>IgnoreQueryFilters</c> gilt immer für die ganze Abfrage. Die Bereiche werden getrennt
/// gelesen und im Speicher zugeordnet: es sind wenige, und die Abfrage bleibt einfach.
/// </para>
/// </remarks>
internal sealed class ApprovalLimitRepository(
    SystemAdminDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IApprovalLimitRepository
{
    public async Task<IReadOnlyList<ApprovalLimitRow>> ListAsync(CancellationToken cancellationToken)
    {
        var limits = await Limits(ActiveLimits()).ToListAsync(cancellationToken).ConfigureAwait(false);
        return await WithDepartmentsAsync(limits, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ApprovalLimitRow?> FindRowAsync(ApprovalLimitId id, CancellationToken cancellationToken)
    {
        var limits = await Limits(ActiveLimits().Where(limit => limit.Id == id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var rows = await WithDepartmentsAsync(limits, cancellationToken).ConfigureAwait(false);
        return rows.Count > 0 ? rows[0] : null;
    }

    public Task<ApprovalLimit?> GetByIdAsync(ApprovalLimitId id, CancellationToken cancellationToken) =>
        context.Set<ApprovalLimit>()
            .AsTracking()
            .FirstOrDefaultAsync(limit => limit.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ApprovalLimitUserRow>> ListUsersAsync(CancellationToken cancellationToken)
    {
        var memberships = ActiveMemberships();

        return await UserRows(
                context.Users
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(user => !user.IsDeleted && memberships.Any(membership => membership.UserId == user.Id)))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<ApprovalLimitUserRow?> FindUserAsync(UserId userId, CancellationToken cancellationToken) =>
        UserRows(
                context.Users
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(user => user.Id == userId))
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>Mandanten- und Löschfilter der Bereiche gelten hier wie im Modell hinterlegt.</summary>
    public Task<bool> DepartmentExistsAsync(DepartmentId departmentId, CancellationToken cancellationToken) =>
        context.Set<Department>().AnyAsync(department => department.Id == departmentId, cancellationToken);

    public Task<bool> ExistsAsync(ApprovalModule module, UserId userId, DepartmentId? departmentId, CancellationToken cancellationToken) =>
        Matching(module, userId, departmentId).AnyAsync(cancellationToken);

    public async Task<decimal?> FindAmountAsync(ApprovalModule module, UserId userId, DepartmentId? departmentId, CancellationToken cancellationToken)
    {
        // Die eindeutigen Indizes lassen höchstens eine Zeile zu.
        var amounts = await Matching(module, userId, departmentId)
            .Select(limit => limit.Amount)
            .Take(1)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return amounts.Count > 0 ? amounts[0] : null;
    }

    public async Task AddAsync(ApprovalLimit limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(limit);

        // Die Firma setzt der Speicher-Interceptor aus der laufenden Anfrage.
        await context.Set<ApprovalLimit>().AddAsync(limit, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Nur eine nicht verfolgte Instanz muss angehängt werden.</summary>
    public void Update(ApprovalLimit limit)
    {
        ArgumentNullException.ThrowIfNull(limit);

        if (context.Entry(limit).State == EntityState.Detached)
        {
            context.Set<ApprovalLimit>().Update(limit);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(ApprovalLimit limit)
    {
        ArgumentNullException.ThrowIfNull(limit);

        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        limit.MarkDeleted(clock.UtcNow, actor);
    }

    /// <summary>
    /// Nicht gelöschte Grenzen dieser Firma für genau Modul, Benutzer und Bereich; die Filter
    /// des Modells (Firma, nicht gelöscht) gelten. «Ohne Bereich» wird ausdrücklich als
    /// leere Spalte gesucht.
    /// </summary>
    private IQueryable<ApprovalLimit> Matching(ApprovalModule module, UserId userId, DepartmentId? departmentId)
    {
        var limits = context.Set<ApprovalLimit>()
            .AsNoTracking()
            .Where(limit => limit.Module == module && limit.UserId == userId);

        if (departmentId is { } department)
        {
            return limits.Where(limit => limit.DepartmentId == department);
        }

        return limits.Where(limit => limit.DepartmentId == null);
    }

    /// <summary>Nicht gelöschte Grenzen dieser Firma, ohne Abfragefilter formuliert.</summary>
    private IQueryable<ApprovalLimit> ActiveLimits()
    {
        var tenantId = context.CurrentTenantId;
        return context.Set<ApprovalLimit>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(limit => !limit.IsDeleted && limit.TenantId == tenantId);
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
    private IQueryable<ApprovalLimitUserRow> UserRows(IQueryable<User> users)
    {
        var memberships = ActiveMemberships();

        return users.Select(user => new ApprovalLimitUserRow(
            user.Id,
            user.UserName,
            user.FirstName,
            user.LastName,
            user.IsLocked,
            user.IsDeleted,
            memberships.Any(membership => membership.UserId == user.Id)));
    }

    /// <summary>
    /// Grenzen mit den Angaben ihres Benutzers. Der Fremdschlüssel stellt sicher, dass es den
    /// Benutzer gibt; gelöscht sein darf er.
    /// </summary>
    private IQueryable<LimitWithUser> Limits(IQueryable<ApprovalLimit> limits)
    {
        var memberships = ActiveMemberships();

        return
            from limit in limits
            join user in context.Users on limit.UserId equals user.Id
            select new LimitWithUser(
                limit.Id,
                limit.Module,
                limit.DepartmentId,
                limit.Amount,
                limit.Description,
                limit.LegacyId,
                limit.Version,
                user.Id,
                user.UserName,
                user.FirstName,
                user.LastName,
                user.IsLocked,
                user.IsDeleted,
                memberships.Any(membership => membership.UserId == user.Id));
    }

    /// <summary>Ergänzt die Bereiche dieser Firma, auch gelöschte.</summary>
    private async Task<IReadOnlyList<ApprovalLimitRow>> WithDepartmentsAsync(
        List<LimitWithUser> limits,
        CancellationToken cancellationToken)
    {
        var departments = new Dictionary<DepartmentId, ApprovalLimitDepartmentRow>();
        if (limits.Any(limit => limit.DepartmentId is not null))
        {
            var tenantId = context.CurrentTenantId;
            var rows = await context.Set<Department>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(department => department.TenantId == tenantId)
                .Select(department => new ApprovalLimitDepartmentRow(department.Id, department.Number, department.Name, department.IsDeleted))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            departments = rows.ToDictionary(row => row.Id);
        }

        return limits
            .Select(limit => new ApprovalLimitRow(
                limit.Id,
                limit.Module,
                new ApprovalLimitUserRow(
                    limit.UserId,
                    limit.UserName,
                    limit.FirstName,
                    limit.LastName,
                    limit.UserIsLocked,
                    limit.UserIsDeleted,
                    limit.UserIsMember),
                limit.DepartmentId is { } departmentId && departments.TryGetValue(departmentId, out var department) ? department : null,
                limit.Amount,
                limit.Description,
                limit.LegacyId,
                limit.Version))
            .ToList();
    }

    /// <summary>Zwischenergebnis der Abfrage: eine Grenze mit ihrem Benutzer, noch ohne Bereich.</summary>
    private sealed record LimitWithUser(
        ApprovalLimitId Id,
        ApprovalModule Module,
        DepartmentId? DepartmentId,
        decimal Amount,
        string Description,
        int? LegacyId,
        uint Version,
        UserId UserId,
        string UserName,
        string FirstName,
        string LastName,
        bool UserIsLocked,
        bool UserIsDeleted,
        bool UserIsMember);
}
