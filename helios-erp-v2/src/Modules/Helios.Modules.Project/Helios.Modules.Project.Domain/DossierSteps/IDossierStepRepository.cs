using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Project.Domain.DossierSteps;

/// <summary>
/// Zugriff auf die Schritte der Dossiers. Implementierungen liefern nur nicht gelöschte Schritte
/// des aktuellen Mandanten; <see cref="IRepository{TEntity,TId}.Remove"/> löscht als Soft Delete.
/// </summary>
public interface IDossierStepRepository : IRepository<DossierStep, DossierStepId>
{
    /// <summary>
    /// Die Schritte einer Ebene, verfolgt: mit <paramref name="dossierOrderId"/> = <c>null</c> die
    /// der Dossier-Checkliste (nur diese, nie die eines Auftrags), sonst die des Auftrags.
    /// </summary>
    Task<IReadOnlyList<DossierStep>> ListAsync(
        DossierId dossierId,
        DossierOrderId? dossierOrderId,
        CancellationToken cancellationToken = default);

    /// <summary>Die Schritte dieser Auftrags-Verknüpfungen, gleich in welchem Dossier; verfolgt.</summary>
    Task<IReadOnlyList<DossierStep>> ListByOrderLinksAsync(
        IReadOnlyCollection<DossierOrderId> dossierOrderIds,
        CancellationToken cancellationToken = default);
}
