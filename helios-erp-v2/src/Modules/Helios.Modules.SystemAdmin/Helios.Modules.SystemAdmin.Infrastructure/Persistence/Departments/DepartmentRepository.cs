using Helios.Modules.SystemAdmin.Application.Departments;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence.Departments;

/// <summary>
/// Datenzugriff auf Bereiche. Mandanten- und Löschfilter der Bereiche sowie das Mitladen der
/// Sparten und Standorte sind im Modell hinterlegt und gelten für jede Abfrage. Sparten und
/// Standorte tragen keinen Löschfilter: Ein Bereich wird mit allen seinen Zeilen geladen, auch
/// den gelöschten.
/// </summary>
internal sealed class DepartmentRepository(
    SystemAdminDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IDepartmentRepository
{
    private DbSet<Department> Departments => context.Set<Department>();

    public async Task<IReadOnlyList<Department>> ListAsync(bool includeDeleted = false, CancellationToken cancellationToken = default)
    {
        if (!includeDeleted)
        {
            return await Departments
                .AsNoTracking()
                .AsSplitQuery()
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        // Ohne die Filter des Modells gilt auch der Mandantenfilter nicht mehr; er wird hier
        // ausdrücklich gesetzt.
        var tenantId = context.CurrentTenantId;
        return await Departments
            .IgnoreQueryFilters()
            .Where(department => department.TenantId == tenantId)
            .AsNoTracking()
            .AsSplitQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Der Bereich wird von EF Core verfolgt; geänderte Felder und neue Zeilen erkennt es beim Speichern selbst.</summary>
    public Task<Department?> GetByIdAsync(DepartmentId id, CancellationToken cancellationToken = default) =>
        Departments.FirstOrDefaultAsync(department => department.Id == id, cancellationToken);

    public async Task AddAsync(Department department, CancellationToken cancellationToken = default) =>
        await Departments.AddAsync(department, cancellationToken).ConfigureAwait(false);

    /// <summary>Nur eine nicht verfolgte Instanz muss angehängt werden.</summary>
    public void Update(Department department)
    {
        if (context.Entry(department).State == EntityState.Detached)
        {
            Departments.Update(department);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt mit Sparten und Standorten als Historie erhalten.</summary>
    public void Remove(Department department)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        department.MarkDeleted(clock.UtcNow, actor);
    }

    /// <summary>Der Abfragefilter beschränkt bereits auf die Firma und auf nicht gelöschte Zuordnungen.</summary>
    public Task<int> CountMembershipsAsync(DepartmentId id, CancellationToken cancellationToken = default) =>
        context.Set<Membership>().CountAsync(membership => membership.DepartmentId == id, cancellationToken);
}
