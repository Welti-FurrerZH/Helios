using Helios.Shared.Application.Business;

namespace Helios.Modules.Invoice.Application.Common.Ports;

/// <summary>
/// Port P-R2 (Entwurf «Rechnung» 6.1): Vorgaben und Zustand der Dossiers. Adapter:
/// <c>Integration/Invoice/Dossiers/InvoiceDossierDirectoryAdapter.cs</c> (Paket R7) mit
/// <c>GetDossierSummaries</c>; Listen mit allen Ids in einem Aufruf, über 200 Ids aufgeteilt.
/// </summary>
public interface IInvoiceDossierDirectory
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Das Dossier, auch ein gesperrtes oder gelöschtes; <c>null</c>, wenn es unbekannt ist.</summary>
    Task<InvoiceDossier?> GetAsync(Guid dossierId, CancellationToken cancellationToken);

    /// <summary>Die Dossiers mit diesen Ids in einem Aufruf; unbekannte fehlen.</summary>
    Task<IReadOnlyList<InvoiceDossier>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
}

/// <summary>Kurzangabe eines Dossiers für die Rechnung (R-01, R-02, R-71, R-79).</summary>
/// <param name="Number">Dossiernummer.</param>
/// <param name="Name2">Bezeichnung des Dossiers (Anzeige).</param>
/// <param name="IsLocked">Nicht aktiv oder abgeschlossen (Vertrag 2.9): nimmt keine Rechnung an.</param>
/// <param name="ClosingDate">Abschlussdatum, auch in der Zukunft.</param>
public sealed record InvoiceDossier(
    Guid Id,
    long? Number,
    string Name2,
    Guid DepartmentId,
    Guid? BranchId,
    Guid? CustomerId,
    BusinessResponsibles Responsibles,
    bool IsLocked,
    DateOnly? ClosingDate,
    bool IsDeleted);

/// <summary>
/// Ersatz-Umsetzung: kein Dossier, leere Listen. Folge: Speichern wird abgelehnt (ohne Dossier
/// keine Rechnung).
/// </summary>
public sealed class UnavailableInvoiceDossierDirectory : IInvoiceDossierDirectory
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<InvoiceDossier?> GetAsync(Guid dossierId, CancellationToken cancellationToken) =>
        Task.FromResult<InvoiceDossier?>(null);

    /// <inheritdoc />
    public Task<IReadOnlyList<InvoiceDossier>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InvoiceDossier>>([]);
}
