using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Domain.DossierSteps;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Project.Infrastructure.Persistence.DossierSteps;

/// <summary>
/// Datenzugriff auf die Schritte. Mandanten- und Löschfilter sind im Modell hinterlegt und gelten
/// für jede Abfrage: Gelöschte Schritte sind unsichtbar.
/// </summary>
internal sealed class DossierStepRepository(
    ProjectDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IDossierStepRepository
{
    private DbSet<DossierStep> Steps => context.Set<DossierStep>();

    /// <summary>Der Schritt wird von EF Core verfolgt.</summary>
    public Task<DossierStep?> GetByIdAsync(DossierStepId id, CancellationToken cancellationToken = default) =>
        Steps.FirstOrDefaultAsync(step => step.Id == id, cancellationToken);

    public Task<bool> ExistsAsync(DossierStepId id, CancellationToken cancellationToken = default) =>
        Steps.AnyAsync(step => step.Id == id, cancellationToken);

    public async Task AddAsync(DossierStep entity, CancellationToken cancellationToken = default) =>
        await Steps.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>Geladene Schritte werden verfolgt; nur eine nicht verfolgte Instanz muss angehängt werden.</summary>
    public void Update(DossierStep entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Steps.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(DossierStep entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public async Task<IReadOnlyList<DossierStep>> ListAsync(
        DossierId dossierId,
        DossierOrderId? dossierOrderId,
        CancellationToken cancellationToken = default)
    {
        var query = Steps.Where(step => step.DossierId == dossierId);

        // Getrennte Bedingungen statt eines Vergleichs mit einem möglicherweise leeren Wert: Die
        // Ebene des Dossiers sind nur die Schritte ohne Auftrag (F-04).
        query = dossierOrderId is { } orderLink
            ? query.Where(step => step.DossierOrderId == orderLink)
            : query.Where(step => step.DossierOrderId == null);

        return await query.ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<DossierStep>> ListByOrderLinksAsync(
        IReadOnlyCollection<DossierOrderId> dossierOrderIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dossierOrderIds);
        if (dossierOrderIds.Count == 0)
        {
            return [];
        }

        var wanted = dossierOrderIds.Distinct().Select(id => (DossierOrderId?)id).ToList();
        return await Steps
            .Where(step => wanted.Contains(step.DossierOrderId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
