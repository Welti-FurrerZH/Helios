using Helios.Modules.Project.Domain.Dossiers;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Project.Domain.DossierOrders;

/// <summary>
/// Zugriff auf die Verknüpfungen «Auftrag im Dossier». Implementierungen liefern nur nicht
/// gelöschte Verknüpfungen des aktuellen Mandanten, verfolgt (die Befehle ändern sie);
/// <see cref="IRepository{TEntity,TId}.Remove"/> löscht als Soft Delete.
/// </summary>
public interface IDossierOrderRepository : IRepository<DossierOrder, DossierOrderId>
{
    /// <summary>Die Verknüpfungen eines Dossiers, auch die übernommenen ohne Auftrag.</summary>
    Task<IReadOnlyList<DossierOrder>> ListByDossierAsync(DossierId dossierId, CancellationToken cancellationToken = default);

    /// <summary>Die Verknüpfung eines Auftrags, gleich in welchem Dossier; <c>null</c>, wenn es keine gibt.</summary>
    Task<DossierOrder?> FindByOrderAsync(Guid orderId, CancellationToken cancellationToken = default);

    /// <summary>Die Verknüpfungen dieser Aufträge in einer Abfrage, gleich in welchem Dossier. Aufträge ohne Verknüpfung fehlen.</summary>
    Task<IReadOnlyList<DossierOrder>> ListByOrdersAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken = default);
}
