using Helios.Modules.Project.Domain.Checklists;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Project.Infrastructure.Persistence.Checklists;

/// <summary>
/// Datenzugriff auf Projektchecklisten. Mandanten- und Löschfilter der Checklisten sowie das
/// Mitladen der Punkte sind im Modell hinterlegt und gelten für jede Abfrage. Punkte tragen
/// keinen Löschfilter: Eine Checkliste wird mit allen ihren Punkten geladen, auch den gelöschten.
/// </summary>
internal sealed class ProjectChecklistRepository(
    ProjectDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IProjectChecklistRepository
{
    private DbSet<ProjectChecklist> Checklists => context.Set<ProjectChecklist>();

    /// <summary>Die Checkliste wird von EF Core verfolgt; geänderte Felder und neue Punkte erkennt es beim Speichern selbst.</summary>
    public Task<ProjectChecklist?> GetByIdAsync(ProjectChecklistId id, CancellationToken cancellationToken = default) =>
        Checklists.FirstOrDefaultAsync(checklist => checklist.Id == id, cancellationToken);

    public Task<bool> ExistsAsync(ProjectChecklistId id, CancellationToken cancellationToken = default) =>
        Checklists.AnyAsync(checklist => checklist.Id == id, cancellationToken);

    public async Task AddAsync(ProjectChecklist entity, CancellationToken cancellationToken = default) =>
        await Checklists.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>Nur eine nicht verfolgte Instanz muss angehängt werden.</summary>
    public void Update(ProjectChecklist entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Checklists.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt mit ihren Punkten als Historie erhalten.</summary>
    public void Remove(ProjectChecklist entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public async Task<IReadOnlyList<ProjectChecklist>> ListAsync(bool includeDeleted = false, CancellationToken cancellationToken = default)
    {
        if (!includeDeleted)
        {
            return await Checklists
                .AsNoTracking()
                .AsSplitQuery()
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        // Ohne die Filter des Modells gilt auch der Mandantenfilter nicht mehr; er wird hier
        // ausdrücklich gesetzt.
        var tenantId = context.CurrentTenantId;
        return await Checklists
            .IgnoreQueryFilters()
            .Where(checklist => checklist.TenantId == tenantId)
            .AsNoTracking()
            .AsSplitQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<ProjectChecklist?> FindIncludingDeletedAsync(ProjectChecklistId id, CancellationToken cancellationToken = default)
    {
        // Wie oben: Der Mandantenfilter wird ausdrücklich gesetzt.
        var tenantId = context.CurrentTenantId;
        return Checklists
            .IgnoreQueryFilters()
            .Where(checklist => checklist.TenantId == tenantId)
            .AsNoTracking()
            .AsSplitQuery()
            .FirstOrDefaultAsync(checklist => checklist.Id == id, cancellationToken);
    }
}
