using Helios.Modules.Project.Application.DossierSteps;
using Helios.Modules.Project.Domain.DossierOrders;

namespace Helios.Modules.Project.Application.DossierOrders;

/// <summary>
/// Liest die Verknüpfung «Auftrag im Dossier» für die Auftrags-Checkliste (Paket «Checkliste und
/// Schritte», <see cref="IDossierOrderLinkLookup"/>) über das Repository dieses Pakets.
/// </summary>
/// <remarks>
/// Ersetzt <see cref="UnavailableDossierOrderLinkLookup"/>; Registrierung im Modul:
/// <c>services.Replace(ServiceDescriptor.Scoped&lt;IDossierOrderLinkLookup, DossierOrderLinkLookup&gt;());</c>
/// </remarks>
public sealed class DossierOrderLinkLookup(IDossierOrderRepository links) : IDossierOrderLinkLookup
{
    /// <inheritdoc />
    public async Task<DossierOrderLinkInfo?> FindAsync(DossierOrderId id, CancellationToken cancellationToken = default)
    {
        if (id.IsEmpty)
        {
            return null;
        }

        var link = await links.GetByIdAsync(id, cancellationToken);
        return link is null ? null : new DossierOrderLinkInfo(link.Id, link.DossierId, link.OrderId, link.ChecklistId);
    }
}
