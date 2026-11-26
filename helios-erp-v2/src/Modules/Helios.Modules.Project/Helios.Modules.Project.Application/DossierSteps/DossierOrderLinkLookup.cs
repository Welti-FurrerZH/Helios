using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;

namespace Helios.Modules.Project.Application.DossierSteps;

/// <summary>Was die Schritte eines Auftrags von seiner Verknüpfung mit dem Dossier brauchen.</summary>
/// <param name="Id">Id der Verknüpfung.</param>
/// <param name="DossierId">Dossier, in dem die Verknüpfung liegt.</param>
/// <param name="OrderId">Auftrag (Modul Aufträge); <c>null</c> bei übernommenen Zeilen ohne Auftrag.</param>
/// <param name="ChecklistId">Auftrags-Checkliste; <c>null</c> = keine.</param>
public sealed record DossierOrderLinkInfo(DossierOrderId Id, DossierId DossierId, Guid? OrderId, Guid? ChecklistId);

/// <summary>
/// Liest eine Verknüpfung «Auftrag im Dossier» (<c>DossierOrder</c>) für die Anzeige der
/// Auftrags-Checkliste: Checkliste und Auftrag als Bezugsdatensatz (R-17).
/// </summary>
/// <remarks>
/// Die Entität <c>DossierOrder</c> und ihr Repository gehören dem Paket «Aufträge im Dossier»
/// (Entwurf 8.1, Paket 3, Welle 2). Bis dahin ist <see cref="UnavailableDossierOrderLinkLookup"/>
/// eingetragen; Paket 3 ersetzt sie durch eine Umsetzung über <c>IDossierOrderRepository</c>.
/// </remarks>
public interface IDossierOrderLinkLookup
{
    /// <summary>Die nicht gelöschte Verknüpfung; <c>null</c>, wenn es sie nicht gibt.</summary>
    Task<DossierOrderLinkInfo?> FindAsync(DossierOrderId id, CancellationToken cancellationToken = default);
}

/// <summary>Umsetzung, solange es keine Aufträge im Dossier gibt: Keine Verknüpfung ist bekannt.</summary>
public sealed class UnavailableDossierOrderLinkLookup : IDossierOrderLinkLookup
{
    /// <inheritdoc />
    public Task<DossierOrderLinkInfo?> FindAsync(DossierOrderId id, CancellationToken cancellationToken = default) =>
        Task.FromResult<DossierOrderLinkInfo?>(null);
}
