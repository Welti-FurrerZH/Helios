using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Project.Infrastructure.Persistence.DossierOrders;

/// <summary>
/// Datenzugriff auf die Verknüpfungen «Auftrag im Dossier». Mandanten- und Löschfilter sind im
/// Modell hinterlegt und gelten für jede Abfrage: Gelöschte Verknüpfungen sind unsichtbar. Alle
/// Abfragen liefern verfolgte Zeilen, weil die Befehle sie ändern.
/// </summary>
internal sealed class DossierOrderRepository(
    ProjectDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IDossierOrderRepository
{
    private DbSet<DossierOrder> Links => context.Set<DossierOrder>();

    public Task<DossierOrder?> GetByIdAsync(DossierOrderId id, CancellationToken cancellationToken = default) =>
        Links.FirstOrDefaultAsync(link => link.Id == id, cancellationToken);

    public Task<bool> ExistsAsync(DossierOrderId id, CancellationToken cancellationToken = default) =>
        Links.AnyAsync(link => link.Id == id, cancellationToken);

    public async Task AddAsync(DossierOrder entity, CancellationToken cancellationToken = default) =>
        await Links.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>Geladene Verknüpfungen werden verfolgt; nur eine nicht verfolgte Instanz muss angehängt werden.</summary>
    public void Update(DossierOrder entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Links.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(DossierOrder entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public async Task<IReadOnlyList<DossierOrder>> ListByDossierAsync(DossierId dossierId, CancellationToken cancellationToken = default) =>
        await Links
            .Where(link => link.DossierId == dossierId)
            .OrderBy(link => link.CreatedAt)
            .ThenBy(link => link.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<DossierOrder?> FindByOrderAsync(Guid orderId, CancellationToken cancellationToken = default) =>
        Links
            .Where(link => link.OrderId == orderId)
            .OrderBy(link => link.CreatedAt)
            .ThenBy(link => link.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<DossierOrder>> ListByOrdersAsync(
        IReadOnlyCollection<Guid> orderIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(orderIds);
        if (orderIds.Count == 0)
        {
            return [];
        }

        var wanted = orderIds.Distinct().Select(id => (Guid?)id).ToList();
        return await Links
            .Where(link => wanted.Contains(link.OrderId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
